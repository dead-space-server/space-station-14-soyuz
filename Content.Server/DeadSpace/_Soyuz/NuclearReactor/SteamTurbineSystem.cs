// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Server.Atmos;
using Content.Server.Atmos.Piping.Components;
using Content.Server.DeadSpace._Soyuz.MultiTilePorts;
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Robust.Server.GameObjects;

namespace Content.Server.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Турбина: забирает энергию у горячего пара и отдаёт её в ВВ-сеть, следуя нагрузке сети.
/// </summary>
public sealed class SteamTurbineSystem : EntitySystem
{
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly MultiTilePortsSystem _ports = default!;
    [Dependency] private readonly ReactorSteamSystem _steam = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SteamTurbineComponent, AtmosDeviceUpdateEvent>(OnAtmosUpdate);

        Subs.BuiEvents<SteamTurbineComponent>(ReactorDeviceUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<ReactorDeviceControlMessage>(OnControl);
        });
    }

    private void OnUiOpened(EntityUid uid, SteamTurbineComponent comp, BoundUIOpenedEvent args)
    {
        UpdateUi(uid, comp);
    }

    private void OnAtmosUpdate(EntityUid uid, SteamTurbineComponent comp, ref AtmosDeviceUpdateEvent args)
    {
        var dt = args.dt;
        if (dt <= 0f)
            return;

        _ports.EnsurePorts(uid);
        var inlet = _ports.GetPipe(uid, "steam_in");
        var outlet = _ports.GetPipe(uid, "steam_out");
        var supplier = _ports.GetSupplier(uid, "power");
        if (inlet == null || outlet == null || supplier == null)
            return;

        var cold = ReactorConstants.TurbineColdTemperature;
        var temperature = inlet.Air.Temperature;
        var pressure = inlet.Air.Pressure;
        var steam = inlet.Air.GetMoles(ReactorConstants.Steam);
        comp.LastInletTemperature = temperature;

        var ramp = comp.RampPosition;
        ramp = Math.Clamp(supplier.CurrentSupply, ramp / comp.RampFactor, ramp * comp.RampFactor);
        ramp = MathF.Max(ramp, comp.RampMinimum);
        comp.RampPosition = MathF.Min(ramp, comp.RatedWatts);

        var flow = 0f;
        var electrical = 0f;

        if (comp.Enabled && steam > 0.05f && temperature > cold + 50f && outlet.Air.Pressure < comp.MaxOutletPressure)
        {
            var efficiency = comp.Efficiency * (1f - cold / temperature);
            var joulesPerMole = ReactorConstants.SteamMolarHeat * (temperature - cold) * efficiency;
            var wanted = comp.RampPosition * dt / joulesPerMole;
            var limit = MathF.Min(comp.MaxFlowMolesPerSecond * comp.FlowLimit * dt, steam);
            flow = MathF.Min(wanted, limit);

            if (flow > 0f)
            {
                electrical = flow * joulesPerMole;
                var exhaust = temperature - (temperature - cold) * efficiency;
                inlet.Air.AdjustMoles(ReactorConstants.Steam, -flow);
                _steam.AddSteam(outlet.Air, flow, exhaust);
            }
        }

        comp.LastFlow = flow / dt;
        comp.LastGeneration = electrical / dt;
        supplier.MaxSupply = comp.PowerSmoothing * (comp.LastGeneration * comp.RampFactor) +
                             (1f - comp.PowerSmoothing) * supplier.MaxSupply;

        UpdateDamage(uid, comp, temperature, pressure, flow > 0f, dt);
    }

    private void UpdateDamage(EntityUid uid, SteamTurbineComponent comp, float temperature, float pressure, bool running, float dt)
    {
        var rate = 0f;
        if (temperature > comp.MaxInletTemperature)
            rate += (temperature - comp.MaxInletTemperature) / 200f;
        if (pressure > comp.MaxInletPressure)
            rate += (pressure - comp.MaxInletPressure) / 1000f;
        if (running && temperature < ReactorConstants.BoilingTemperature + 20f)
            rate += 0.5f;

        if (rate > 0f)
            comp.Damage += rate * dt;
        else
            comp.Damage = MathF.Max(0f, comp.Damage - 0.1f * dt);

        if (comp.Damage >= 100f)
        {
            _steam.SmallExplosion(uid, comp.ExplosionIntensity, comp.ExplosionSlope, comp.ExplosionMaxTileIntensity);
            return;
        }

        if (comp.Damage >= 60f && !comp.WarnAnnounced)
        {
            comp.WarnAnnounced = true;
            _steam.Announce(uid, "turbine-announce-warning");
        }
        else if (comp.Damage < 30f)
        {
            comp.WarnAnnounced = false;
        }

        var state = comp.Damage >= 75f ? ReactorMachineState.Critical
            : comp.Damage >= 40f ? ReactorMachineState.Warning
            : comp.LastFlow > 0.05f ? ReactorMachineState.Active
            : ReactorMachineState.Off;

        if (state != comp.State)
        {
            comp.State = state;
            _appearance.SetData(uid, ReactorVisuals.State, state);
        }

        UpdateUi(uid, comp);
    }

    private void OnControl(EntityUid uid, SteamTurbineComponent comp, ReactorDeviceControlMessage msg)
    {
        switch (msg.Id)
        {
            case "enabled":
                comp.Enabled = msg.Value > 0.5f;
                break;
            case "flow":
                comp.FlowLimit = Math.Clamp(msg.Value / 100f, 0f, 1f);
                break;
        }

        UpdateUi(uid, comp);
    }

    private void UpdateUi(EntityUid uid, SteamTurbineComponent comp)
    {
        if (!_ui.IsUiOpen(uid, ReactorDeviceUiKey.Key))
            return;

        var damageTone = comp.Damage >= 75f ? ReactorUiTone.Danger : comp.Damage >= 40f ? ReactorUiTone.Warning : ReactorUiTone.Normal;
        var lines = new List<ReactorUiLine>
        {
            new(Loc.GetString("reactor-line-state"), Loc.GetString("reactor-state-" + comp.State.ToString().ToLowerInvariant()), NuclearReactorSystem.StateTone(comp.State)),
            new(Loc.GetString("turbine-line-power"), $"{comp.LastGeneration / 1_000_000f:0.00} МВт / {comp.RatedWatts / 1_000_000f:0} МВт"),
            new(Loc.GetString("turbine-line-flow"), $"{comp.LastFlow:0.0} моль/с"),
            new(Loc.GetString("turbine-line-inlet"), $"{comp.LastInletTemperature:0} K"),
            new(Loc.GetString("turbine-line-damage"), $"{comp.Damage:0} %", damageTone),
        };

        var controls = new List<ReactorUiControl>
        {
            ReactorUiControl.Toggle("enabled", Loc.GetString("turbine-ctl-enabled"), comp.Enabled),
            ReactorUiControl.Slider("flow", Loc.GetString("turbine-ctl-flow"), 0f, 100f, 1f, comp.FlowLimit * 100f, "%"),
        };

        _ui.SetUiState(uid, ReactorDeviceUiKey.Key, new ReactorDeviceBuiState(MetaData(uid).EntityName, lines, controls));
    }
}
