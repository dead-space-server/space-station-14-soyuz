// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Explosion.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Construction.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.Popups;
using Content.Shared.Radiation.Components;
using Content.Shared.Repairable;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using static Content.Server.DeadSpace._Soyuz.Fusion.FusionPhysics;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

public sealed partial class FusionSystem : EntitySystem
{
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly SharedWiresSystem _wires = default!;
    [Dependency] private readonly NodeContainerSystem _nodes = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    private readonly Dictionary<GasMixture, int> _branches = new(ReferenceEqualityComparer.Instance);
    private readonly List<(NeutronConverterComponent Module, GasMixture Input, GasMixture Output)> _coolers = new();
    private readonly List<(GasMixture Output, GasMixture Packet)> _returns = new();
    private float _elapsed;
    private static readonly GasMixture Empty = GasMixture.SpaceGas;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(PowerNetSystem));
        SubscribeLocalEvent<FusionConsoleComponent, FusionControlMessage>(OnControl);
        SubscribeLocalEvent<IsotopeSeparatorComponent, FusionControlMessage>(OnSeparator);
        SubscribeLocalEvent<FusionChamberComponent, AttemptChangePanelEvent>(OnChamberPanel);
        SubscribeLocalEvent<FusionChamberComponent, RepairedEvent>(OnChamberRepaired);
        SubscribeLocalEvent<NeutronConverterComponent, RepairedEvent>(OnModuleRepaired);
        SubscribeLocalEvent<NeutronConverterComponent, AtmosDeviceUpdateEvent>(OnCoolantUpdate);
        SubscribeLocalEvent<NeutronConverterComponent, AttemptChangePanelEvent>(OnModulePanel);
        SubscribeLocalEvent<FusionChamberComponent, UnanchorAttemptEvent>((_, c, ev) =>
        {
            if (c.Energy > 0 || c.Hull >= c.Warning)
                Block(ev);
        });
        SubscribeLocalEvent<NeutronConverterComponent, UnanchorAttemptEvent>((_, m, ev) =>
        {
            if (m.Pending > 0 || m.Temperature >= m.Warning)
                Block(ev);
        });
    }

    private void OnChamberPanel(Entity<FusionChamberComponent> ent, ref AttemptChangePanelEvent ev)
    {
        if (!ev.Open && (ent.Comp.Energy > 0 || ent.Comp.Hull >= ent.Comp.Warning))
            BlockPanel(ent.Owner, ref ev);
    }

    private void OnModulePanel(Entity<NeutronConverterComponent> ent, ref AttemptChangePanelEvent ev)
    {
        if (!ev.Open && (ent.Comp.Pending > 0 || ent.Comp.Temperature >= ent.Comp.Warning))
            BlockPanel(ent.Owner, ref ev);
    }

    private void BlockPanel(EntityUid uid, ref AttemptChangePanelEvent ev)
    {
        ev.Cancelled = true;
        if (ev.User is {} user)
            _popup.PopupEntity(Loc.GetString("fusion-unsafe"), uid, user);
    }

    private void Block(UnanchorAttemptEvent ev)
    {
        ev.FailMessage = "fusion-unsafe";
        ev.Cancel();
    }

    private void OnCoolantUpdate(EntityUid uid, NeutronConverterComponent m, ref AtmosDeviceUpdateEvent args)
    {
        // Defer withdrawals until all pumps on this atmos step have supplied their pipes.
        m.CoolantInterval += args.dt;
    }

    public override void Update(float frameTime)
    {
        if (frameTime <= 0 || !float.IsFinite(frameTime))
            return;

        var modules = EntityQueryEnumerator<NeutronConverterComponent, PowerSupplierComponent>();
        while (modules.MoveNext(out var uid, out var m, out var supply))
        {
            Settle(m, supply.Net != null ? supply.CurrentSupply / Mega : 0, frameTime);
            if (m.CoolantInterval > 0)
                CollectCooler(uid, m);
        }

        FlushCoolers();

        modules = EntityQueryEnumerator<NeutronConverterComponent, PowerSupplierComponent>();
        while (modules.MoveNext(out var uid, out var m, out _))
        {
            var wear = m.Temperature >= m.Critical ? m.DamageRate * frameTime : 0;
            m.Integrity = UpdateIntegrity(uid, m.Integrity, wear);
            if (m.Integrity <= 0)
                QueueDel(uid);
        }

        var cores = EntityQueryEnumerator<FusionChamberComponent, PowerConsumerComponent>();
        while (cores.MoveNext(out var uid, out var c, out var power))
            RunChamber(uid, c, power, frameTime);

        var separators = EntityQueryEnumerator<IsotopeSeparatorComponent, PowerConsumerComponent>();
        while (separators.MoveNext(out var uid, out var s, out var power))
            Separate(uid, s, power, frameTime);

        _elapsed += frameTime;
        if (_elapsed >= 0.5f)
        {
            _elapsed %= 0.5f;
            Refresh();
        }
        else
        {
            // Acknowledge controls after the physics step without adding extra graph samples.
            foreach (var uid in _changedControls)
            {
                if (TryComp(uid, out FusionConsoleComponent? console))
                    RefreshConsole(uid, console);
                else if (TryComp(uid, out IsotopeSeparatorComponent? separator))
                    RefreshSeparator(uid, separator);
            }
        }
        _changedControls.Clear();
    }

    private void OnChamberRepaired(Entity<FusionChamberComponent> ent, ref RepairedEvent args)
    {
        ent.Comp.Integrity = 1;
    }

    private void OnModuleRepaired(Entity<NeutronConverterComponent> ent, ref RepairedEvent args)
    {
        ent.Comp.Integrity = 1;
    }

    private float UpdateIntegrity(EntityUid uid, float integrity, float wear)
    {
        if (!TryComp(uid, out DamageableComponent? damage))
            return Positive(integrity - wear);

        var existing = damage.TotalDamage.Float();
        integrity = Positive(MathF.Min(integrity, 1 - existing / 100) - wear);
        // Keep the final point of destruction in RunChamber so a hot core still ruptures.
        if (integrity <= 0)
            return 0;

        // Record thermal wear as weldable damage. Keep sub-point precision in the simulation
        // and batch updates while hot instead of sending a damage event every power tick.
        var missing = MathF.Min(99.99f, (1 - integrity) * 100) - existing;
        if (missing >= 0.01f && (existing == 0 || wear == 0 || missing >= 1))
        {
            var heat = new DamageSpecifier { DamageDict = { ["Heat"] = missing } };
            _damageable.ChangeDamage((uid, damage), heat, ignoreResistances: true,
                interruptsDoAfters: false, ignoreGlobalModifiers: true);
        }
        return integrity;
    }

    private GasMixture Pipe(EntityUid uid, string name) =>
        _nodes.TryGetNode(uid, name, out PipeNode? node) ? node.Air : Empty;

    private void Put(GasMixture output, Gas gas, float amount, float temperature)
    {
        if (amount <= 0)
            return;
        var packet = new GasMixture(output.Volume) { Temperature = temperature };
        packet.SetMoles(gas, amount);
        _atmos.Merge(output, packet);
    }

    private void Separate(EntityUid uid, IsotopeSeparatorComponent s, PowerConsumerComponent power, float dt)
    {
        var input = Pipe(uid, "steam");
        var product = Pipe(uid, "deuterium");
        s.Steam = input.GetMoles(Gas.WaterVapor);
        s.Production = 0;
        s.Powered = s.Enabled && Transform(uid).Anchored && power.Net != null && power.ReceivedPower >= s.Demand;
        if (!s.Powered || input == product || !CanOutput(product) || s.Extraction is <= 0 or > 1)
            return;

        var steam = Intake(input, Gas.WaterVapor, s.TargetRate / s.Extraction, dt, ref s.SteamRemainder);
        var extracted = steam * s.Extraction;
        Put(product, Gas.Deuterium, extracted, input.Temperature);
        s.Production = extracted / dt;
    }

    private void RunChamber(EntityUid uid, FusionChamberComponent c, PowerConsumerComponent power, float dt)
    {
        c.Helium = Positive(c.Helium);
        var anchored = Transform(uid).Anchored;
        var exhaust = Pipe(uid, "helium");
        var feed = anchored && !c.Scram && !_wires.IsPanelOpen(uid);
        var d = Intake(Pipe(uid, "deuterium"), Gas.Deuterium, feed ? c.Feed : 0, dt, ref c.RemainderD);
        var t = Intake(Pipe(uid, "tritium"), Gas.Tritium, feed ? c.TritiumFeed : 0, dt, ref c.RemainderT);
        c.Deuterium += d;
        c.Tritium += t;
        c.IntakeD = d / dt;
        c.IntakeT = t / dt;
        var room = anchored && CanOutput(exhaust) ? c.Exhaust * dt : 0;
        var vent = Exhaust(c, room, dt);
        Put(exhaust, Gas.Helium, vent.Helium, Atmospherics.T20C);
        Put(exhaust, Gas.Deuterium, vent.Deuterium, Atmospherics.T20C);
        Put(exhaust, Gas.Tritium, vent.Tritium, Atmospherics.T20C);

        Advance(c, anchored && power.Net != null ? power.ReceivedPower / Mega : 0, dt);
        var missed = c.Neutrons;
        foreach (var id in c.Slots)
        {
            if (id is not {} module || !TryComp(module, out NeutronConverterComponent? m) || m.Chamber != uid)
                continue;
            Capture(c, m, dt);
            missed -= m.Absorbed;
        }
        missed = Positive(missed);
        c.Radiation = missed * c.EscapeFraction;
        c.Heat += missed - c.Radiation;
        c.Hull += (missed - c.Radiation) * dt / c.HullCapacity;
        if (TryComp(uid, out RadiationSourceComponent? source))
        {
            source.Intensity = c.Radiation * c.RadiationFactor;
            source.Enabled = source.Intensity > 0;
        }

        var wear = c.Hull >= c.Critical ? dt * c.DamageRate * c.Hull / c.Critical : 0;
        c.Integrity = UpdateIntegrity(uid, c.Integrity, wear);
        if (c.Integrity > 0 || TerminatingOrDeleted(uid))
            return;
        var intensity = RuptureIntensity(c);
        if (intensity > 0)
            _explosion.QueueExplosion(uid, "Default", intensity, 5, 100);
        QueueDel(uid);
    }

    private void CollectCooler(EntityUid uid, NeutronConverterComponent m)
    {
        var input = Pipe(uid, "inlet");
        var output = Pipe(uid, "outlet");
        m.InletPressure = input.Pressure;
        m.OutletPressure = output.Pressure;
        m.Inlet = input.Temperature;
        m.ReturnTemperature = m.Outlet = output.Temperature;
        m.Flow = m.Cooling = 0;
        if (!Transform(uid).Anchored || CoolantAmount(input, output) <= Atmospherics.GasMinMoles)
        {
            // The heat is already stored in the shell. Do not carry it to a later packet.
            m.DirectHeat = m.Exposure = m.CoolantInterval = 0;
            return;
        }

        _branches[input] = _branches.GetValueOrDefault(input) + 1;
        _coolers.Add((m, input, output));
    }

    private void FlushCoolers()
    {
        // Split a shared inlet evenly. Return the heated packets only after all
        // withdrawals, so a series loop cannot process the same gas twice in one step.
        foreach (var (m, input, output) in _coolers)
        {
            var amount = CoolantAmount(input, output, _branches[input]--);
            var packet = input.Remove(amount);
            var capacity = _atmos.GetHeatCapacity(packet, false) / Mega;
            m.Cooling = HeatGas(m, packet, capacity) / m.CoolantInterval;
            m.Flow = packet.TotalMoles / m.CoolantInterval;
            m.Outlet = packet.Temperature;
            m.CoolantInterval = 0;
            _returns.Add((output, packet));
        }

        foreach (var (output, packet) in _returns)
            _atmos.Merge(output, packet);
        foreach (var (m, _, output) in _coolers)
            m.ReturnTemperature = output.Temperature;

        _branches.Clear();
        _coolers.Clear();
        _returns.Clear();
    }
}
