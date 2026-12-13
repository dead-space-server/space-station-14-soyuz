// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Server.Atmos.EntitySystems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Construction.Components;
using Content.Shared.Damage.Components;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.Popups;
using Content.Shared.Radiation.Components;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using static Content.Server.DeadSpace._Soyuz.Fusion.FusionPhysics;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

public sealed partial class FusionSystem : EntitySystem
{
    [Dependency] private readonly NodeContainerSystem _nodes = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    private float _elapsed;
    private static readonly GasMixture Empty = GasMixture.SpaceGas;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(PowerNetSystem));
        SubscribeLocalEvent<FusionConsoleComponent, FusionControlMessage>(OnControl);
        SubscribeLocalEvent<IsotopeSeparatorComponent, FusionControlMessage>(OnSeparator);
        SubscribeLocalEvent<FusionChamberComponent, AttemptChangePanelEvent>(OnChamberPanel);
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
        ev.FailMessage = Loc.GetString("fusion-unsafe");
        ev.Cancel();
    }

    public override void Update(float frameTime)
    {
        if (frameTime <= 0 || !float.IsFinite(frameTime))
            return;

        var modules = EntityQueryEnumerator<NeutronConverterComponent, PowerSupplierComponent>();
        while (modules.MoveNext(out var uid, out var m, out var supply))
        {
            Settle(m, supply.Net != null ? supply.CurrentSupply / Mega : 0, frameTime);
            Cool(uid, m, frameTime);
            // Without flow the unused energy stays in the casing as ordinary heat.
            m.DirectHeat = 0;
            if (m.Temperature >= m.Critical)
                m.Integrity = MathF.Max(0, m.Integrity - m.DamageRate * frameTime);
            m.Integrity = MathF.Min(m.Integrity, Integrity(uid));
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

    private float Integrity(EntityUid uid) => TryComp(uid, out DamageableComponent? damage)
        ? Math.Clamp(1 - damage.TotalDamage.Float() / 100, 0, 1) : 1;

    private GasMixture Pipe(EntityUid uid, string name) =>
        _nodes.TryGetNode(uid, name, out PipeNode? node) ? node.Air : Empty;

    private static float Take(GasMixture input, Gas gas, float amount)
    {
        if (input.Immutable)
            return 0;
        var before = input.GetMoles(gas);
        var take = Positive(MathF.Min(before, amount));
        if (take <= 0 || !float.IsFinite(before))
            return 0;
        // Never credit more than the actual difference in the floating-point pipe inventory.
        var left = before - take;
        if (before - left > amount)
            left = MathF.BitIncrement(left);
        input.SetMoles(gas, left);
        return before - left;
    }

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
        s.OutputPressure = product.Pressure;
        s.Production = 0;
        s.Powered = s.Enabled && Transform(uid).Anchored && power.Net != null && power.ReceivedPower >= s.Power;
        if (!s.Powered || input == product || s.Extraction is <= 0 or > 1)
            return;

        var amount = MathF.Min(s.SteamRate * dt, Room(product, s.MaxPressure, input.Temperature) / s.Extraction);
        var steam = Take(input, Gas.WaterVapor, amount);
        var extracted = steam * s.Extraction;
        Put(product, Gas.Deuterium, extracted, input.Temperature);
        s.Production = extracted / dt;
    }

    private void RunChamber(EntityUid uid, FusionChamberComponent c, PowerConsumerComponent power, float dt)
    {
        c.Helium = Positive(c.Helium);
        var anchored = Transform(uid).Anchored;
        var exhaust = Pipe(uid, "helium");
        var feed = anchored && !c.Scram ? c.FeedRate * dt : 0;
        c.IntakeD = Take(Pipe(uid, "deuterium"), Gas.Deuterium, MathF.Min(feed, c.FuelCapacity * c.Feed / 100 - c.Deuterium)) / dt;
        c.IntakeT = Take(Pipe(uid, "tritium"), Gas.Tritium, MathF.Min(feed, c.FuelCapacity * c.TritiumFeed / 100 - c.Tritium)) / dt;
        c.Deuterium += c.IntakeD * dt;
        c.Tritium += c.IntakeT * dt;
        var vent = anchored ? MathF.Min(c.Helium, c.VentRate * dt * c.Exhaust / 100) : 0;
        vent = MathF.Min(vent, Room(exhaust, Atmospherics.MaxOutputPressure, Atmospherics.T20C));
        Put(exhaust, Gas.Helium, vent, Atmospherics.T20C);
        c.Vent = vent / dt;
        c.Helium -= vent;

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

        c.Integrity = MathF.Min(c.Integrity, Integrity(uid));
        if (c.Hull >= c.Critical)
            c.Integrity = MathF.Max(0, c.Integrity - dt * c.DamageRate * c.Hull / c.Critical);
        if (c.Integrity > 0 || TerminatingOrDeleted(uid))
            return;
        var intensity = RuptureIntensity(c);
        if (intensity > 0)
            _explosion.QueueExplosion(uid, "Default", intensity, 5, 100);
        QueueDel(uid);
    }

    private void Cool(EntityUid uid, NeutronConverterComponent m, float dt)
    {
        var input = Pipe(uid, "inlet");
        var output = Pipe(uid, "outlet");
        m.Inlet = input.Temperature;
        m.ReturnTemperature = m.Outlet = output.Temperature;
        m.Flow = m.Cooling = 0;
        var amount = CoolantAmount(m, input, output, dt);
        if (amount <= Atmospherics.GasMinMoles || !Transform(uid).Anchored)
            return;

        var packet = input.Remove(amount);
        // Use the prototype heat capacity in J/K, not the accelerated thermomachine scale.
        m.Cooling = HeatGas(m, packet, _atmos.GetHeatCapacity(packet, false) / Mega) / dt;
        m.Flow = packet.TotalMoles / dt;
        m.Outlet = packet.Temperature;
        _atmos.Merge(output, packet);
        m.ReturnTemperature = output.Temperature;
    }
}
