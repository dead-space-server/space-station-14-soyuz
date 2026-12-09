// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Server.Atmos;
using Content.Server.Atmos.Piping.Components;
using Content.Server.DeadSpace._Soyuz.MultiTilePorts;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Robust.Server.GameObjects;

namespace Content.Server.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Парогенератор: берёт воду из ближайшего бака и подаёт пар в трубу.
/// </summary>
public sealed class SteamGeneratorSystem : EntitySystem
{
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly MultiTilePortsSystem _ports = default!;
    [Dependency] private readonly PowerReceiverSystem _power = default!;
    [Dependency] private readonly ReactorSteamSystem _steam = default!;
    [Dependency] private readonly ReactorWaterSystem _water = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SteamGeneratorComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<SteamGeneratorComponent, AtmosDeviceUpdateEvent>(OnAtmosUpdate);

        Subs.BuiEvents<SteamGeneratorComponent>(ReactorDeviceUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<ReactorDeviceControlMessage>(OnControl);
        });
    }

    private void OnInit(EntityUid uid, SteamGeneratorComponent comp, ComponentInit args)
    {
        comp.Boiler = new GasMixture(comp.BoilerVolume) { Temperature = Atmospherics.T20C };
    }

    private void OnUiOpened(EntityUid uid, SteamGeneratorComponent comp, BoundUIOpenedEvent args)
    {
        UpdateUi(uid, comp);
    }

    private void OnAtmosUpdate(EntityUid uid, SteamGeneratorComponent comp, ref AtmosDeviceUpdateEvent args)
    {
        var dt = args.dt;
        if (dt <= 0f)
            return;

        _ports.EnsurePorts(uid);
        var outlet = _ports.GetPipe(uid, "steam_out");
        var boiler = comp.Boiler;

        comp.TankSearchTimer -= dt;
        if (comp.Tank == null || TerminatingOrDeleted(comp.Tank.Value) || comp.TankSearchTimer <= 0f)
        {
            comp.Tank = _water.FindTank(uid, comp.TankRange);
            comp.TankSearchTimer = 3f;
        }

        var produced = 0f;
        if (comp.Enabled && _power.IsPowered(uid))
        {
            var wanted = comp.Rate * comp.MaxRate * dt;
            var units = wanted / comp.MolesPerWaterUnit;
            var taken = comp.Tank != null ? _water.TakeWater(comp.Tank.Value, units) : 0f;
            produced = taken * comp.MolesPerWaterUnit;

            if (produced > 0f)
                _steam.AddSteam(boiler, produced, comp.OutputTemperature);

            if (taken < units * 0.5f)
                comp.DryTimer += dt;
            else
                comp.DryTimer = MathF.Max(0f, comp.DryTimer - dt);
        }
        else
        {
            comp.DryTimer = MathF.Max(0f, comp.DryTimer - dt);
        }

        comp.LastProduced = produced / dt;

        if (boiler.Pressure > comp.ValvePressure && boiler.TotalMoles > 0.1f)
        {
            var excess = (boiler.Pressure - comp.ValvePressure) * boiler.Volume / (Atmospherics.R * MathF.Max(1f, boiler.Temperature));
            _steam.Vent(uid, boiler, excess / boiler.TotalMoles);
        }

        if (outlet != null && boiler.GetMoles(ReactorConstants.Steam) > 0.01f && boiler.Pressure > outlet.Air.Pressure)
            _steam.MoveSteam(boiler, outlet.Air, comp.MaxOutflowMolesPerSecond * dt);

        var critical = boiler.Pressure >= comp.CriticalPressure || comp.DryTimer >= comp.DryRunLimit;
        var warning = critical || boiler.Pressure >= comp.ValvePressure * 0.9f || comp.DryTimer > 3f;

        if (critical)
        {
            comp.CriticalTimer += dt;
            if (comp.CriticalTimer >= comp.CriticalDelay)
            {
                _steam.SmallExplosion(uid, 500f, 1.5f, 40f);
                return;
            }
        }
        else
        {
            comp.CriticalTimer = MathF.Max(0f, comp.CriticalTimer - dt);
        }

        if (warning && !comp.WarnAnnounced)
        {
            comp.WarnAnnounced = true;
            _steam.Announce(uid, "generator-announce-warning");
        }
        else if (!warning)
        {
            comp.WarnAnnounced = false;
        }

        var state = critical ? ReactorMachineState.Critical
            : warning ? ReactorMachineState.Warning
            : produced > 0f ? ReactorMachineState.Active
            : ReactorMachineState.Off;

        if (state != comp.State)
        {
            comp.State = state;
            _appearance.SetData(uid, ReactorVisuals.State, state);
        }

        UpdateUi(uid, comp);
    }

    private void OnControl(EntityUid uid, SteamGeneratorComponent comp, ReactorDeviceControlMessage msg)
    {
        switch (msg.Id)
        {
            case "enabled":
                comp.Enabled = msg.Value > 0.5f;
                break;
            case "rate":
                comp.Rate = Math.Clamp(msg.Value / 100f, 0f, 1f);
                break;
            case "valve":
                comp.ValvePressure = Math.Clamp(msg.Value, 2000f, 8000f);
                break;
        }

        UpdateUi(uid, comp);
    }

    private void UpdateUi(EntityUid uid, SteamGeneratorComponent comp)
    {
        if (!_ui.IsUiOpen(uid, ReactorDeviceUiKey.Key))
            return;

        var water = 0f;
        var capacity = 0f;
        var hasTank = comp.Tank != null && _water.TryGetLevel(comp.Tank.Value, out water, out capacity);

        var lines = new List<ReactorUiLine>
        {
            new(Loc.GetString("reactor-line-state"), Loc.GetString("reactor-state-" + comp.State.ToString().ToLowerInvariant()), NuclearReactorSystem.StateTone(comp.State)),
            new(Loc.GetString("generator-line-tank"), hasTank ? $"{water:0} / {capacity:0}" : Loc.GetString("generator-no-tank"), hasTank ? ReactorUiTone.Normal : ReactorUiTone.Danger),
            new(Loc.GetString("generator-line-production"), $"{comp.LastProduced:0.0} моль/с"),
            new(Loc.GetString("reactor-line-pressure"), $"{comp.Boiler.Pressure:0} кПа", comp.Boiler.Pressure >= comp.ValvePressure * 0.9f ? ReactorUiTone.Warning : ReactorUiTone.Normal),
            new(Loc.GetString("reactor-line-steam-temp"), $"{comp.Boiler.Temperature:0} K"),
        };

        if (comp.DryTimer > 3f)
            lines.Add(new ReactorUiLine(Loc.GetString("generator-line-dry"), $"{MathF.Max(0f, comp.DryRunLimit - comp.DryTimer):0} с", ReactorUiTone.Danger));

        var controls = new List<ReactorUiControl>
        {
            ReactorUiControl.Toggle("enabled", Loc.GetString("generator-ctl-enabled"), comp.Enabled),
            ReactorUiControl.Slider("rate", Loc.GetString("generator-ctl-rate"), 0f, 100f, 1f, comp.Rate * 100f, "%"),
            ReactorUiControl.Slider("valve", Loc.GetString("generator-ctl-valve"), 2000f, 8000f, 100f, comp.ValvePressure, "кПа"),
        };

        _ui.SetUiState(uid, ReactorDeviceUiKey.Key, new ReactorDeviceBuiState(MetaData(uid).EntityName, lines, controls));
    }
}
