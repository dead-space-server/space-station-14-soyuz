// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Server.Atmos;
using Content.Server.Atmos.Piping.Components;
using Content.Server.DeadSpace._Soyuz.MultiTilePorts;
using Content.Server.Power.EntitySystems;
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Robust.Server.GameObjects;

namespace Content.Server.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Конденсатор: охлаждает пар до воды и возвращает её в бак.
/// </summary>
public sealed class SteamCondenserSystem : EntitySystem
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

        SubscribeLocalEvent<SteamCondenserComponent, AtmosDeviceUpdateEvent>(OnAtmosUpdate);

        Subs.BuiEvents<SteamCondenserComponent>(ReactorDeviceUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
        });
    }

    private void OnUiOpened(EntityUid uid, SteamCondenserComponent comp, BoundUIOpenedEvent args)
    {
        UpdateUi(uid, comp);
    }

    private void OnAtmosUpdate(EntityUid uid, SteamCondenserComponent comp, ref AtmosDeviceUpdateEvent args)
    {
        var dt = args.dt;
        if (dt <= 0f)
            return;

        _ports.EnsurePorts(uid);
        var inlet = _ports.GetPipe(uid, "steam_in");
        if (inlet == null)
            return;

        comp.TankSearchTimer -= dt;
        if (comp.Tank == null || TerminatingOrDeleted(comp.Tank.Value) || comp.TankSearchTimer <= 0f)
        {
            comp.Tank = _water.FindTank(uid, comp.TankRange);
            comp.TankSearchTimer = 3f;
        }

        var condensed = 0f;
        var steam = inlet.Air.GetMoles(ReactorConstants.Steam);

        if (comp.Tank != null && steam > 0.01f && _power.IsPowered(uid))
        {
            var perMole = ReactorConstants.SteamMolarHeat * MathF.Max(0f, inlet.Air.Temperature - ReactorConstants.BoilingTemperature) +
                          comp.LatentHeatPerMole;
            var byCooling = comp.CoolingWatts * dt / perMole;
            var wanted = MathF.Min(MathF.Min(steam, comp.MaxMolesPerSecond * dt), byCooling);

            var added = _water.AddWater(comp.Tank.Value, wanted * comp.WaterUnitsPerMole);
            condensed = added / comp.WaterUnitsPerMole;

            if (condensed > 0f)
            {
                inlet.Air.AdjustMoles(ReactorConstants.Steam, -condensed);
                _steam.HeatRoom(uid, condensed * perMole * comp.RoomHeatFraction);
            }
        }

        comp.LastRate = condensed / dt;

        var state = condensed > 0f ? ReactorMachineState.Active : ReactorMachineState.Off;
        if (state != comp.State)
        {
            comp.State = state;
            _appearance.SetData(uid, ReactorVisuals.State, state);
        }

        UpdateUi(uid, comp);
    }

    private void UpdateUi(EntityUid uid, SteamCondenserComponent comp)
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
            new(Loc.GetString("condenser-line-rate"), $"{comp.LastRate:0.0} моль/с"),
        };

        _ui.SetUiState(uid, ReactorDeviceUiKey.Key, new ReactorDeviceBuiState(MetaData(uid).EntityName, lines, new List<ReactorUiControl>()));
    }
}
