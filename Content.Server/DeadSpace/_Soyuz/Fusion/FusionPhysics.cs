// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Numerics;
using Content.Shared.Atmos;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

public static class FusionPhysics
{
    public const float Mega = 1_000_000;
    // Grid-local N, E, S, W. A module at zero rotation faces south.
    public static readonly Vector2[] Directions = [Vector2.UnitY, Vector2.UnitX, -Vector2.UnitY, -Vector2.UnitX];

    public static bool Fits(Vector2 offset, Vector2 facing, int slot) =>
        Vector2.DistanceSquared(offset, Directions[slot] * 3) < 0.0001f &&
        Vector2.Dot(facing, Directions[slot]) < -0.9999f;

    public static float Positive(float value) => float.IsFinite(value) ? MathF.Max(0, value) : 0;

    public static void Shutdown(FusionChamberComponent c)
    {
        c.Scram = true;
        c.Feed = c.TritiumFeed = c.Heater = 0;
    }

    public static void Advance(FusionChamberComponent c, float received, float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0)
            return;
        c.Hull = Positive(c.Hull);
        c.Burn = Positive(c.Burn);
        c.Integrity = Math.Clamp(Positive(c.Integrity), 0, 1);
        c.Energy = Positive(c.Energy);
        c.Deuterium = Positive(c.Deuterium);
        c.Tritium = Positive(c.Tritium);
        c.Helium = Positive(c.Helium);
        c.Load = Positive(received);
        c.Powered = c.Demand > 0 && c.Load >= c.Demand * 0.9999f;
        c.Radiation = 0;
        var field = c.Powered ? c.Field / 100f : 0;
        c.Confinement = Math.Clamp(field / c.RequiredField, 0, 1);
        var fuel = MathF.Min(c.Deuterium, c.Tritium);
        var balance = 2 * fuel / MathF.Max(0.001f, c.Deuterium + c.Tritium);
        var purity = 1 / (1 + c.Helium / c.FuelCapacity);
        c.Stability = balance * purity * c.Confinement * c.Integrity;
        if (field < c.MinField && c.Energy > 0)
            Shutdown(c);

        var heater = c.Scram || field < c.MinField || fuel <= 0 ? 0 :
            MathF.Min(c.Load, c.HeaterLoad * c.Heater / 100) * c.Coupling;
        c.Energy += heater * dt;
        var temperature = c.Plasma / c.Optimum;
        var rate = c.MaxBurn * MathF.Min(temperature, 1) * MathF.Min(1, c.Density) * c.Stability;
        var pairs = c.Scram || field < c.MinField || c.Plasma < c.Ignition
            ? 0 : MathF.Min(fuel, Positive(rate * dt));
        c.Deuterium -= pairs;
        c.Tritium -= pairs;
        c.Helium += pairs;
        c.Burn = pairs / dt;
        c.Energy += pairs * c.Yield * (1 - c.NeutronFraction);

        // A collapsed field dumps stored heat much faster than a controlled shutdown.
        var loss = (c.LinearLoss + c.CubicLoss * temperature * temperature) * temperature;
        loss += c.Energy * c.QuenchRate * (1 - c.Confinement);
        if (c.Scram)
            loss += c.Energy * c.QuenchRate * 0.2f;
        var released = MathF.Min(c.Energy, loss * dt);
        if (c.Scram && c.Energy - released < 0.1f)
        {
            released = c.Energy;
            c.Field = 0;
            c.Scram = false;
        }
        c.Energy -= released;
        c.Heat = c.Load - heater + released / dt;
        c.Hull += c.Heat * dt / c.HullCapacity;
    }

    public static float Exchange(float hot, float cold, float hotCapacity, float coldCapacity, float conductance)
    {
        var equilibrium = 1 / (1 / hotCapacity + 1 / coldCapacity);
        return Positive((hot - cold) * MathF.Min(equilibrium, conductance));
    }

    public static void Capture(FusionChamberComponent c, NeutronConverterComponent m, float dt)
    {
        var derate = Math.Clamp((m.Critical - m.Temperature) / (m.Critical - m.Warning), 0, 1);
        // Avoid asymptotic operation just below cutoff when the loop is completely dry.
        m.DryTime = m.Flow <= 0 && m.Temperature >= m.Warning && c.Burn > 0 ? m.DryTime + dt : 0;
        if (m.Temperature >= m.Critical || m.DryTime >= m.MaxDryTime)
            m.Tripped = true;

        m.Absorbed = m.Enabled && !m.Tripped
            ? MathF.Min(c.Neutrons / 4, m.MaxAbsorption) * derate * m.Integrity : 0;
        m.Offered = MathF.Min(m.MaxOutput, m.Absorbed * Math.Clamp(m.Efficiency, 0, 1));
        m.Pending = m.Offered * dt;
        m.Contact = Exchange(c.Hull, m.Temperature, c.HullCapacity, m.Capacity,
            m.Conductance * dt * derate * m.Integrity) / dt;
        c.Hull -= m.Contact * dt / c.HullCapacity;
        m.Temperature += (m.Absorbed - m.Offered + m.Contact) * dt / m.Capacity;
    }

    public static void Settle(NeutronConverterComponent m, float supplied, float dt)
    {
        m.Temperature = Positive(m.Temperature);
        m.Integrity = Math.Clamp(Positive(m.Integrity), 0, 1);
        m.Pending = Positive(m.Pending);
        var used = MathF.Min(m.Pending, Positive(supplied * dt));
        m.Delivered = used / dt;
        m.Temperature += (m.Pending - used) / m.Capacity;
        m.Pending = m.Absorbed = m.Contact = m.Offered = 0;
    }

    public static float Room(GasMixture output, float limit, float temperature) =>
        output.Immutable ? 0 : Positive((limit - output.Pressure) * output.Volume /
            (Atmospherics.R * MathF.Max(temperature, output.Temperature)));

    public static float CoolantAmount(NeutronConverterComponent m, GasMixture input, GasMixture output, float dt)
    {
        if (input.Immutable || output.Immutable || input == output || input.Volume <= 0 || output.Volume <= 0)
            return 0;
        var delta = input.Pressure - output.Pressure;
        var hot = MathF.Max(m.Temperature, MathF.Max(input.Temperature, output.Temperature));
        var equilibrium = delta / (Atmospherics.R * (input.Temperature / input.Volume + hot / output.Volume));
        return Positive(MathF.Min(equilibrium, MathF.Min(m.MaxFlow, delta * m.FlowConductance) * (m.Valve / 100f) * dt));
    }

    public static float HeatGas(NeutronConverterComponent m, GasMixture packet, float capacity)
    {
        if (capacity <= 0 || !float.IsFinite(capacity))
            return 0;
        var heat = Exchange(MathF.Min(Atmospherics.Tmax, m.Temperature), packet.Temperature,
            m.Capacity, capacity, capacity * m.GasTransfer);
        packet.Temperature += heat / capacity;
        m.Temperature -= heat / m.Capacity;
        return heat;
    }
}
