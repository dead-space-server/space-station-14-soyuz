// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Server.Atmos;
using Content.Server.Atmos.Piping.Components;
using Content.Server.DeadSpace._Soyuz.MultiTilePorts;
using Content.Server.NodeContainer.Nodes;
using Content.Shared.Atmos;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Content.Shared.Popups;
using Content.Shared.Radiation.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Логика реактора: стержни греют корпус, корпус греет пар, нестабильность и аварии.
/// </summary>
public sealed class NuclearReactorSystem : EntitySystem
{
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly ItemSlotsSystem _itemSlots = default!;
    [Dependency] private readonly MultiTilePortsSystem _ports = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly ReactorSteamSystem _steam = default!;

    private readonly List<GasData> _gases = new();

    private readonly record struct GasData(int Index, ReactorGasPrototype Proto);

    private readonly record struct RodSummary(
        float Heat,
        float Instability,
        float ModeratorMultiplier,
        float ModeratorStability,
        float Decay,
        int Spent,
        int Loaded);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NuclearReactorComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<NuclearReactorComponent, AtmosDeviceUpdateEvent>(OnAtmosUpdate);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        Subs.BuiEvents<NuclearReactorComponent>(ReactorDeviceUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<ReactorDeviceControlMessage>(OnControl);
        });

        RebuildGases();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<ReactorGasPrototype>())
            RebuildGases();
    }

    private void RebuildGases()
    {
        _gases.Clear();
        foreach (var proto in _prototype.EnumeratePrototypes<ReactorGasPrototype>())
        {
            if (!Enum.TryParse<Gas>(proto.Gas, true, out var gas))
            {
                Log.Warning($"Газ '{proto.Gas}' из прототипа {proto.ID} не найден в Gas, пропущен.");
                continue;
            }

            _gases.Add(new GasData((int) gas, proto));
        }
    }

    private void OnInit(EntityUid uid, NuclearReactorComponent comp, ComponentInit args)
    {
        comp.Chamber = new GasMixture(comp.ChamberVolume) { Temperature = Atmospherics.T20C };
        comp.BodyTemperature = Atmospherics.T20C;
    }

    private void OnUiOpened(EntityUid uid, NuclearReactorComponent comp, BoundUIOpenedEvent args)
    {
        UpdateUi(uid, comp);
    }

    private void OnAtmosUpdate(EntityUid uid, NuclearReactorComponent comp, ref AtmosDeviceUpdateEvent args)
    {
        var dt = args.dt;
        if (dt <= 0f)
            return;

        _ports.EnsurePorts(uid);

        var chamber = comp.Chamber;
        var steamIn = _ports.GetPipe(uid, "steam_in");
        var additiveIn = _ports.GetPipe(uid, "additive_in");
        var steamOut = _ports.GetPipe(uid, "steam_out");

        Intake(comp, steamIn, comp.SteamInLimit, dt);
        Intake(comp, additiveIn, comp.AdditiveLimit, dt);

        var room = _steam.GetRoom(uid);
        var ambient = room?.Temperature ?? Atmospherics.T20C;
        var steamMoles = chamber.GetMoles(ReactorConstants.Steam);

        if (comp.AutoMode && !comp.Scrammed && comp.BodyTemperature >= comp.AutoScramTemperature)
            Scram(uid, comp);

        UpdateInsertion(comp, chamber, steamMoles > 1f, dt);

        var rods = CollectRods(uid, comp, dt);
        ApplyGases(comp, chamber, dt, out var coolingJoules, out var gasBonus, out var gasStability);

        var runaway = 1f + MathF.Max(0f, comp.Instability - 0.5f) * 2f;
        var generated = rods.Heat * rods.ModeratorMultiplier * (1f + gasBonus) * runaway + rods.Decay;
        comp.ThermalPower = generated;

        var tempFactor = Math.Clamp((comp.BodyTemperature - 600f) / 1400f, 0f, 1.5f);
        var stability = 0.002f + rods.ModeratorStability + gasStability;
        comp.Instability = Math.Clamp(comp.Instability + (rods.Instability * tempFactor - stability) * dt, 0f, 1.5f);

        var exchanged = ExchangeHeat(comp, chamber, steamMoles, dt);
        var loss = comp.LossWattsPerKelvin * (comp.BodyTemperature - ambient) * dt;
        comp.BodyTemperature = MathF.Max(Atmospherics.TCMB,
            comp.BodyTemperature + (generated * dt - exchanged - loss - coolingJoules) / comp.BodyHeatCapacity);

        if (steamOut != null && chamber.GetMoles(ReactorConstants.Steam) > 0.01f && chamber.Pressure > steamOut.Air.Pressure)
            _steam.MoveSteam(chamber, steamOut.Air, comp.MaxOutflowMolesPerSecond * dt);

        if (comp.Scrammed && chamber.Pressure > comp.VentPressure)
            _steam.Vent(uid, chamber, comp.VentMolesPerSecond * dt / MathF.Max(1f, chamber.TotalMoles));

        UpdateDanger(uid, comp, dt);
        UpdateRadiation(uid, comp, rods.Spent);
        UpdateUi(uid, comp);
    }

    private void Intake(NuclearReactorComponent comp, PipeNode? inlet, float limit, float dt)
    {
        if (inlet == null || limit <= 0f)
            return;

        var pipe = inlet.Air;
        var chamber = comp.Chamber;
        if (pipe.TotalMoles <= 0.01f || pipe.Temperature <= 0f || pipe.Pressure <= chamber.Pressure)
            return;

        var deficit = limit - chamber.Pressure;
        if (deficit <= 0f)
            return;

        var wanted = deficit * chamber.Volume / (pipe.Temperature * Atmospherics.R);
        wanted = MathF.Min(MathF.Min(wanted, comp.MaxIntakeMolesPerSecond * dt), pipe.TotalMoles);
        if (wanted <= 0f)
            return;

        var removed = pipe.Remove(wanted);
        var capacityChamber = _steam.HeatCapacity(chamber) + comp.BodyHeatCapacity;
        var capacityRemoved = _steam.HeatCapacity(removed);
        var temperature = chamber.Temperature;
        if (capacityChamber + capacityRemoved > 0f)
            temperature = (chamber.Temperature * capacityChamber + removed.Temperature * capacityRemoved) / (capacityChamber + capacityRemoved);

        for (var i = 0; i < Atmospherics.TotalNumberOfGases; i++)
            chamber.AdjustMoles(i, removed.GetMoles(i));

        chamber.Temperature = temperature;
    }

    private void UpdateInsertion(NuclearReactorComponent comp, GasMixture chamber, bool hasSteam, float dt)
    {
        if (comp.Scrammed)
        {
            comp.CurrentInsertion = 0f;
            comp.AutoInsertion = 0f;
            return;
        }

        float target;
        if (comp.AutoMode)
        {
            if (!hasSteam)
            {
                comp.AutoInsertion = MathF.Max(0f, comp.AutoInsertion - 0.05f * dt);
            }
            else
            {
                var error = comp.AutoTargetTemperature - chamber.Temperature;
                var change = Math.Clamp(error / 1000f * 0.04f, -0.04f, 0.025f);
                comp.AutoInsertion = Math.Clamp(comp.AutoInsertion + change * dt, 0f, 1f);
            }

            target = comp.AutoInsertion;
        }
        else
        {
            target = comp.Insertion;
        }

        var step = comp.InsertionSpeed * dt;
        comp.CurrentInsertion = Math.Clamp(target, comp.CurrentInsertion - step, comp.CurrentInsertion + step);
    }

    private RodSummary CollectRods(EntityUid uid, NuclearReactorComponent comp, float dt)
    {
        var heat = 0f;
        var instability = 0f;
        var multiplier = 1f;
        var stability = 0f;
        var decay = 0f;
        var spent = 0;
        var loaded = 0;
        var insertion = comp.CurrentInsertion;

        for (var i = 0; i < NuclearReactorComponent.SlotCount; i++)
        {
            if (!_itemSlots.TryGetSlot(uid, NuclearReactorComponent.SlotPrefix + i, out var slot) ||
                slot.Item is not { } item ||
                !TryComp(item, out ReactorRodComponent? rod))
            {
                continue;
            }

            loaded++;

            if (rod.Spent)
            {
                decay += rod.DecayHeatWatts;
                spent++;
                continue;
            }

            multiplier *= rod.ModeratorFactor;
            stability += rod.StabilityPerSecond;

            if (rod.HeatWatts <= 0f)
                continue;

            var curve = MathF.Min(1f, rod.Fuel / 0.15f);
            heat += rod.HeatWatts * insertion * curve;
            instability += rod.Instability * insertion;

            rod.Fuel = MathF.Max(0f, rod.Fuel - rod.BurnPerSecond * insertion * dt);
            if (rod.Fuel <= 0f)
                SetSpent(item, rod);
        }

        return new RodSummary(heat, instability, multiplier, stability, decay, spent, loaded);
    }

    public void SetSpent(EntityUid rodUid, ReactorRodComponent rod)
    {
        rod.Spent = true;
        rod.Fuel = 0f;
        _appearance.SetData(rodUid, ReactorRodVisuals.Spent, true);

        if (TryComp(rodUid, out RadiationSourceComponent? radiation))
            radiation.Intensity = rod.RadiationSpent;
    }

    private void ApplyGases(NuclearReactorComponent comp, GasMixture chamber, float dt, out float cooling, out float bonus, out float stability)
    {
        cooling = 0f;
        bonus = 0f;
        stability = 0f;

        foreach (var gas in _gases)
        {
            var moles = chamber.GetMoles(gas.Index);
            if (moles <= 0.001f)
                continue;

            var saturation = MathF.Min(1f, moles / 10f);
            bonus += gas.Proto.OutputBonus * saturation;
            stability += gas.Proto.StabilityPerSecond * saturation;

            var consumed = MathF.Min(moles, gas.Proto.Rate * dt);
            chamber.AdjustMoles(gas.Index, -consumed);
            cooling += consumed * gas.Proto.CoolingPerMole;
        }
    }

    private float ExchangeHeat(NuclearReactorComponent comp, GasMixture chamber, float steamMoles, float dt)
    {
        var capacityGas = _steam.HeatCapacity(chamber);
        if (capacityGas < 1f)
            return 0f;

        var difference = comp.BodyTemperature - chamber.Temperature;
        var coefficient = comp.HeatTransferWattsPerKelvin * MathF.Min(1f, steamMoles / 5f);
        var equilibrium = MathF.Abs(difference) * capacityGas * comp.BodyHeatCapacity / (capacityGas + comp.BodyHeatCapacity);
        var joules = Math.Clamp(coefficient * difference * dt, -equilibrium, equilibrium);

        chamber.Temperature += joules / capacityGas;
        return joules;
    }

    private void UpdateDanger(EntityUid uid, NuclearReactorComponent comp, float dt)
    {
        var pressure = comp.Chamber.Pressure;
        var critical = comp.BodyTemperature >= comp.CriticalTemperature ||
                       pressure >= comp.CriticalPressure ||
                       comp.Instability >= 1.2f;
        var warning = critical ||
                      comp.BodyTemperature >= comp.WarningTemperature ||
                      pressure >= comp.WarningPressure ||
                      comp.Instability >= 0.75f;

        if (critical)
        {
            comp.CriticalTimer += dt;
            if (!comp.CritAnnounced)
            {
                comp.CritAnnounced = true;
                _steam.Announce(uid, "reactor-announce-critical");
            }

            if (comp.CriticalTimer >= comp.CriticalDelay)
            {
                Explode(uid, comp);
                return;
            }
        }
        else
        {
            comp.CriticalTimer = MathF.Max(0f, comp.CriticalTimer - dt * 2f);
            if (comp.CriticalTimer <= 0f)
                comp.CritAnnounced = false;
        }

        if (warning && !comp.WarnAnnounced)
        {
            comp.WarnAnnounced = true;
            _steam.Announce(uid, "reactor-announce-warning");
        }
        else if (!warning && comp.BodyTemperature < comp.WarningTemperature * 0.85f && comp.Instability < 0.5f)
        {
            comp.WarnAnnounced = false;
        }

        var state = critical ? ReactorMachineState.Critical
            : warning ? ReactorMachineState.Warning
            : comp.ThermalPower > 10000f ? ReactorMachineState.Active
            : ReactorMachineState.Off;

        if (state != comp.State)
        {
            comp.State = state;
            _appearance.SetData(uid, ReactorVisuals.State, state);
        }
    }

    private void UpdateRadiation(EntityUid uid, NuclearReactorComponent comp, int spent)
    {
        if (!TryComp(uid, out RadiationSourceComponent? radiation))
            return;

        radiation.Intensity = 0.2f + comp.ThermalPower / 1_000_000f * 0.4f + spent * 1.5f;
        radiation.Enabled = radiation.Intensity > 0.3f;
    }

    private void Explode(EntityUid uid, NuclearReactorComponent comp)
    {
        var intensity = comp.ExplosionIntensity + comp.Chamber.TotalMoles * comp.ExplosionIntensityPerMole;
        _steam.Explode(uid, intensity, comp.ExplosionSlope, comp.ExplosionMaxTileIntensity);
        QueueDel(uid);
    }

    private void Scram(EntityUid uid, NuclearReactorComponent comp)
    {
        comp.Scrammed = true;
        comp.Insertion = 0f;
        comp.AutoMode = false;
        comp.CurrentInsertion = 0f;
        comp.AutoInsertion = 0f;
        _steam.Announce(uid, "reactor-announce-scram");
    }

    private void OnControl(EntityUid uid, NuclearReactorComponent comp, ReactorDeviceControlMessage msg)
    {
        switch (msg.Id)
        {
            case "insertion":
                comp.Insertion = Math.Clamp(msg.Value / 100f, 0f, 1f);
                break;
            case "auto":
                comp.AutoMode = msg.Value > 0.5f && !comp.Scrammed;
                if (comp.AutoMode)
                    comp.AutoInsertion = comp.CurrentInsertion;
                break;
            case "auto_temp":
                comp.AutoTargetTemperature = Math.Clamp(msg.Value, 600f, 2000f);
                break;
            case "steam_limit":
                comp.SteamInLimit = Math.Clamp(msg.Value, 0f, 6000f);
                break;
            case "additive_limit":
                comp.AdditiveLimit = Math.Clamp(msg.Value, 0f, 3000f);
                break;
            case "scram":
                Scram(uid, comp);
                break;
            case "reset_scram":
                comp.Scrammed = false;
                break;
            default:
                if (msg.Id.StartsWith("eject:") && int.TryParse(msg.Id.AsSpan(6), out var slot))
                    Eject(uid, comp, slot, msg.Actor);
                break;
        }

        UpdateUi(uid, comp);
    }

    private void Eject(EntityUid uid, NuclearReactorComponent comp, int slot, EntityUid user)
    {
        if (slot < 0 || slot >= NuclearReactorComponent.SlotCount)
            return;

        if (comp.CurrentInsertion > 0.01f || comp.BodyTemperature > 500f)
        {
            _popup.PopupEntity(Loc.GetString("reactor-eject-denied"), uid, user);
            return;
        }

        _itemSlots.TryEject(uid, NuclearReactorComponent.SlotPrefix + slot, user, out _);
    }

    private void UpdateUi(EntityUid uid, NuclearReactorComponent comp)
    {
        if (!_ui.IsUiOpen(uid, ReactorDeviceUiKey.Key))
            return;

        _ui.SetUiState(uid, ReactorDeviceUiKey.Key, BuildState(uid, comp));
    }

    public ReactorDeviceBuiState BuildState(EntityUid uid, NuclearReactorComponent comp)
    {
        var chamber = comp.Chamber;
        var temperatureTone = comp.BodyTemperature >= comp.CriticalTemperature ? ReactorUiTone.Danger
            : comp.BodyTemperature >= comp.WarningTemperature ? ReactorUiTone.Warning
            : ReactorUiTone.Normal;
        var instabilityTone = comp.Instability >= 1.2f ? ReactorUiTone.Danger
            : comp.Instability >= 0.75f ? ReactorUiTone.Warning
            : ReactorUiTone.Normal;

        var lines = new List<ReactorUiLine>
        {
            new(Loc.GetString("reactor-line-state"), Loc.GetString("reactor-state-" + comp.State.ToString().ToLowerInvariant()), StateTone(comp.State)),
            new(Loc.GetString("reactor-line-body-temp"), $"{comp.BodyTemperature:0} K", temperatureTone),
            new(Loc.GetString("reactor-line-steam-temp"), $"{chamber.Temperature:0} K"),
            new(Loc.GetString("reactor-line-pressure"), $"{chamber.Pressure:0} кПа", chamber.Pressure >= comp.WarningPressure ? ReactorUiTone.Warning : ReactorUiTone.Normal),
            new(Loc.GetString("reactor-line-power"), $"{comp.ThermalPower / 1_000_000f:0.00} МВт"),
            new(Loc.GetString("reactor-line-instability"), $"{comp.Instability * 100f:0} %", instabilityTone),
            new(Loc.GetString("reactor-line-insertion"), $"{comp.CurrentInsertion * 100f:0} %"),
        };

        if (comp.CriticalTimer > 0f)
            lines.Add(new ReactorUiLine(Loc.GetString("reactor-line-countdown"), $"{MathF.Max(0f, comp.CriticalDelay - comp.CriticalTimer):0} с", ReactorUiTone.Danger));

        lines.Add(new ReactorUiLine(Loc.GetString("reactor-line-steam-moles"), $"{chamber.GetMoles(ReactorConstants.Steam):0.0} моль"));
        foreach (var gas in _gases)
        {
            var moles = chamber.GetMoles(gas.Index);
            if (moles < 0.05f)
                continue;

            var gasName = gas.Proto.Name ?? gas.Proto.Gas;
            if (Loc.TryGetString(gasName, out var localized))
                gasName = localized;

            lines.Add(new ReactorUiLine(gasName, $"{moles:0.0} моль"));
        }

        var controls = new List<ReactorUiControl>
        {
            ReactorUiControl.Slider("insertion", Loc.GetString("reactor-ctl-insertion"), 0f, 100f, 1f, comp.Insertion * 100f, "%", !comp.AutoMode && !comp.Scrammed),
            ReactorUiControl.Toggle("auto", Loc.GetString("reactor-ctl-auto"), comp.AutoMode, !comp.Scrammed),
            ReactorUiControl.Slider("auto_temp", Loc.GetString("reactor-ctl-auto-temp"), 600f, 2000f, 25f, comp.AutoTargetTemperature, "K"),
            ReactorUiControl.Slider("steam_limit", Loc.GetString("reactor-ctl-steam-limit"), 0f, 6000f, 50f, comp.SteamInLimit, "кПа"),
            ReactorUiControl.Slider("additive_limit", Loc.GetString("reactor-ctl-additive-limit"), 0f, 3000f, 50f, comp.AdditiveLimit, "кПа"),
            comp.Scrammed
                ? ReactorUiControl.Button("reset_scram", Loc.GetString("reactor-ctl-reset-scram"))
                : ReactorUiControl.Button("scram", Loc.GetString("reactor-ctl-scram")),
        };

        for (var i = 0; i < NuclearReactorComponent.SlotCount; i++)
        {
            var text = Loc.GetString("reactor-slot-empty", ("slot", i + 1));
            var canEject = false;

            if (_itemSlots.TryGetSlot(uid, NuclearReactorComponent.SlotPrefix + i, out var slot) &&
                slot.Item is { } item)
            {
                canEject = true;
                var name = MetaData(item).EntityName;
                if (TryComp(item, out ReactorRodComponent? rod))
                {
                    text = rod.Spent
                        ? Loc.GetString("reactor-slot-spent", ("slot", i + 1), ("name", name))
                        : Loc.GetString("reactor-slot-rod", ("slot", i + 1), ("name", name), ("fuel", (int) (rod.Fuel * 100f)));
                }
                else
                {
                    text = $"{i + 1}: {name}";
                }
            }

            lines.Add(new ReactorUiLine(string.Empty, text, canEject ? ReactorUiTone.Normal : ReactorUiTone.Warning));
            if (canEject)
                controls.Add(ReactorUiControl.Button($"eject:{i}", Loc.GetString("reactor-ctl-eject", ("slot", i + 1))));
        }

        return new ReactorDeviceBuiState(MetaData(uid).EntityName, lines, controls);
    }

    public static ReactorUiTone StateTone(ReactorMachineState state)
    {
        return state switch
        {
            ReactorMachineState.Active => ReactorUiTone.Good,
            ReactorMachineState.Warning => ReactorUiTone.Warning,
            ReactorMachineState.Critical => ReactorUiTone.Danger,
            _ => ReactorUiTone.Normal
        };
    }
}
