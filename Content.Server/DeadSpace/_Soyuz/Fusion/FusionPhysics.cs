// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.Fusion;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

public static class FusionPhysics
{
    public const float Mega = 1_000_000;
    private const float ActiveGasHeatingMultiplier = 16f;
    private const float ExcessDensityLossFraction = 0.15f;

    // Grid-local N, E, S, W. A module at zero rotation faces south.
    public static readonly Vector2[] Directions = [Vector2.UnitY, Vector2.UnitX, -Vector2.UnitY, -Vector2.UnitX];

    public static bool Fits(Vector2 offset, Vector2 facing, int slot) =>
        Vector2.DistanceSquared(offset, Directions[slot] * 3) < 0.0001f &&
        Vector2.Dot(facing, Directions[slot]) < -0.9999f;

    public static float Positive(float value) => float.IsFinite(value) ? MathF.Max(0, value) : 0;

    public static void Shutdown(FusionChamberComponent c)
    {
        c.Auto = FusionAutoStage.Off;
        c.Scram = true;
        c.Feed = c.TritiumFeed = c.Heater = 0;
    }

    // Set controls before the power solve. Only prepaid output on the chamber's own
    // HV network can supplement the external starting budget.
    public static void Regulate(FusionChamberComponent c, float localSupply, float dt)
    {
        if (c.Auto == FusionAutoStage.Off || c.Scram || dt <= 0)
            return;

        const float external = 4.65f;
        var charge = c.HeatingDensity * c.FuelCapacity;
        var temperature = c.Plasma / c.Optimum;
        c.Exhaust = c.NominalBurn + 0.1f;
        if (temperature < 0.05f && MathF.Max(c.Deuterium, c.Tritium) > charge * 1.1f)
        {
            // Do not dump the operator's excess fuel automatically.
            c.Auto = FusionAutoStage.PurgeRequired;
            c.Heater = c.Field = c.Feed = c.TritiumFeed = 0;
            return;
        }

        if (MathF.Min(c.Deuterium, c.Tritium) < charge - 0.001f && temperature < 0.05f)
        {
            c.Auto = FusionAutoStage.Filling;
            c.Field = c.Heater = 0;
            c.Feed = Math.Clamp((charge - c.Deuterium) / dt, 0, c.NominalBurn);
            c.TritiumFeed = Math.Clamp((charge - c.Tritium) / dt, 0, c.NominalBurn);
            return;
        }

        // Track the RF resonance. Field and auxiliaries take precedence over heating.
        c.Field = c.RequiredField + 0.05f * FusionChamberComponent.ReferenceField;
        var budget = Positive(external + localSupply - c.BaseDemand);
        c.Heater = MathF.Min(budget, Math.Clamp((0.98f - temperature) * 200, 0, 18));

        // Replace burnt pairs first. Build the working charge only when hot enough
        // to absorb fresh fuel. Stop filling a side if its counterpart runs dry.
        var ramp = Math.Clamp((temperature - 0.82f) * 0.6f, 0, 0.06f);
        var running = c.Density >= 0.90f && temperature >= 0.9f;
        c.Auto = running ? FusionAutoStage.Running :
            ramp > 0 ? FusionAutoStage.Ramp : FusionAutoStage.Heating;
        var rate = running ? c.NominalBurn : MathF.Min(c.NominalBurn, c.Burn + ramp);
        var limit = MathF.Min(c.FuelCapacity * 1.1f, MathF.Min(c.Deuterium, c.Tritium) + 0.1f);
        c.Feed = Valve(c.Deuterium);
        c.TritiumFeed = Valve(c.Tritium);

        float Valve(float amount) => Math.Clamp(rate + MathF.Max(0, charge - amount), 0,
            MathF.Min(c.NominalBurn, Positive((limit - amount) / dt)));
    }

    // Each valve draws its own gas. Credit only the amount actually removed from the pipe.
    public static float Intake(GasMixture input, Gas gas, float rate, float dt, ref float remainder)
    {
        if (input.Immutable || rate <= 0 || dt <= 0)
        {
            remainder = 0;
            return 0;
        }

        var available = Positive(input.GetMoles(gas));
        var requested = Positive(rate * dt + remainder);
        var dose = MathF.Min(available, requested);
        var left = available - dose;
        if (available - left > dose)
            left = MathF.BitIncrement(left);
        var taken = available - left;
        remainder = dose - taken;
        if (taken > 0)
            input.SetMoles(gas, left);
        return taken;
    }

    // Amounts in mol. Helium has priority and all gases share the same outlet capacity.
    public static (float Helium, float Deuterium, float Tritium) Exhaust(FusionChamberComponent c, float room, float dt)
    {
        c.Vent = c.FuelLoss = 0;
        if (dt <= 0 || room <= 0 || c.Exhaust <= 0)
            return default;

        var capacity = MathF.Min(room, c.Exhaust * dt);
        var helium = MathF.Min(c.Helium, capacity);
        c.Helium -= helium;
        c.Vent = helium / dt;

        // At high burn rates the selective range grows with helium production.
        var selective = MathF.Max(c.NominalBurn, c.Burn) + 0.2f;
        var fuel = c.Deuterium + c.Tritium;
        if (c.Exhaust <= selective || c.Scram || c.Burn <= 0 || fuel <= 0)
            return (helium, 0, 0);

        var excess = (c.Exhaust - selective) * dt;
        var fraction = MathF.Min(1, MathF.Min(excess, capacity - helium) / fuel);
        var d = c.Deuterium * fraction;
        var t = c.Tritium * fraction;
        c.Deuterium -= d;
        c.Tritium -= t;
        c.FuelLoss = (d + t) / dt;
        return (helium, d, t);
    }

    // Smooth game approximation of D-T reactivity, normalized at the nominal temperature.
    private static float Reactivity(float temperature)
    {
        // Reciprocal form avoids overflowing T^4 above the reference temperature.
        if (temperature <= 0)
            return 0;
        var inverse = 1 / temperature;
        return 1 / (0.28f * inverse * inverse * inverse * inverse + 0.72f);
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
        var field = c.Powered ? c.Field : 0;
        if (c.Coil == FusionCoil.Superconducting)
            field *= 1 - Math.Clamp((c.Hull - 4800) / 1600, 0, 1);
        c.ActualField = field;
        c.Confinement = Math.Clamp(field / c.RequiredField, 0, 1);
        var fuel = MathF.Min(c.Deuterium, c.Tritium);
        var density = c.Density;
        var total = c.Deuterium + c.Tritium;
        var balance = total > 0 ? 4 * (c.Deuterium / total) * (c.Tritium / total) : 0;
        var purity = 1 / (1 + c.Helium / c.FuelCapacity);
        var quality = purity * c.Confinement * c.Integrity;
        c.Stability = balance * quality;

        c.Heating = c.Scram || field < c.MinField || fuel <= 0 ? 0 :
            MathF.Min(c.Load, c.Heater) * c.Coupling;
        c.Energy += c.Heating * dt;
        var temperature = c.Plasma / c.Optimum;
        var reactivity = Reactivity(temperature);
        if (c.Lining == FusionLining.Beryllium)
            reactivity *= 1.08f;
        // Reacting pairs depend on the inventory, not the valve positions. A step
        // change in feed first dilutes the plasma. Burn responds over several seconds,
        // so it can overshoot the supply and draw from the accumulated fuel.
        var target = c.NominalBurn * (c.Deuterium / c.FuelCapacity) * (c.Tritium / c.FuelCapacity)
            * reactivity * quality;
        var response = c.BurnResponseTime > 0 ? 1 - MathF.Exp(-dt / c.BurnResponseTime) : 1;
        var rate = c.Burn + (target - c.Burn) * response;
        var pairs = c.Scram || field < c.MinField || c.Energy <= 0 ? 0 : MathF.Min(fuel, Positive(rate * dt));
        c.Deuterium -= pairs;
        c.Tritium -= pairs;
        c.Helium += pairs;
        c.Burn = pairs / dt;
        // Helium deposits its energy immediately. The remaining ash dilutes the next step.
        var selfHeat = c.Power - c.Neutrons;
        c.Energy += selfHeat * dt;

        // Dense hot plasma radiates more. Wall damage represents contamination by impurities.
        var loss = (c.LinearLoss + c.ImpurityLoss * (1 - c.Integrity)) * temperature;
        // At higher densities a purely quadratic density factor cancels the increase in
        // fusion heating. Keep cubic temperature losses for the reference charge and
        // let the extra fuel contribute losses proportional to temperature instead.
        var densitySquared = density * density;
        var referenceLoss = MathF.Min(densitySquared, 1f) * temperature * temperature * temperature;
        var excessLoss = MathF.Max(densitySquared - 1f, 0f) * ExcessDensityLossFraction * temperature;
        var hotLoss = c.CubicLoss * (referenceLoss + excessLoss);
        if (c.Coil == FusionCoil.HighTemperature)
            hotLoss *= 0.90f;
        loss += hotLoss;
        if (c.Lining == FusionLining.Composite)
            loss *= 0.92f;
        // Entrained fuel cools to ambient in the exhaust, returning its heat to the wall.
        loss += c.FuelLoss * c.PlasmaCapacity * c.Optimum * temperature / (4 * c.FuelCapacity);
        // A collapsed field dumps stored heat much faster than a controlled shutdown.
        loss += c.Energy * c.QuenchRate * (1 - c.Confinement);
        if (c.Scram)
            loss += c.Energy * c.QuenchRate * 0.2f;
        var released = MathF.Min(c.Energy, loss * dt);
        // Loss of confinement dissipates the plasma without resetting the operator's controls.
        if ((c.Scram || field < c.MinField) && c.Energy - released < 0.1f)
        {
            released = c.Energy;
            if (c.Scram)
            {
                c.Field = 0;
                c.Scram = false;
            }
        }
        c.HeatMargin = selfHeat - released / dt;
        c.Energy -= released;
        c.Heat = c.Load - c.Heating + released / dt;
        c.Hull += c.Heat * dt / c.HullCapacity;
    }

    public static float Exchange(float hot, float cold, float hotCapacity, float coldCapacity, float conductance)
    {
        var equilibrium = 1 / (1 / hotCapacity + 1 / coldCapacity);
        return Positive((hot - cold) * MathF.Min(equilibrium, conductance));
    }

    // Nominal electrical fraction at 1100 K. The characteristic temperature sets
    // the slope. At 0 K the high-efficiency insert reaches 60%.
    public static float ConverterEfficiency(FusionInsert insert, float temperature)
    {
        const float reference = 1100f;
        var nominal = insert switch
        {
            FusionInsert.Efficient => 0.35f,
            FusionInsert.Thermal => 0.1375f,
            FusionInsert.Reinforced => 0.1875f,
            _ => 0.275f,
        };
        var scale = insert == FusionInsert.Efficient ? 1540f : reference;
        return nominal * ((scale + reference) / (scale + Positive(temperature)));
    }

    public static void Capture(FusionChamberComponent c, NeutronConverterComponent m, float dt)
    {
        m.StepStartTemperature = m.Temperature;
        m.OperatingTemperature ??= m.Temperature;
        m.Absorbed = m.Enabled ? c.Neutrons / c.Slots.Length * Math.Clamp(m.Integrity, 0, 1) : 0;
        m.Offered = m.Absorbed * m.Efficiency;
        m.Pending = m.Offered * dt;
        // Heat is accumulated over all power ticks between two atmos updates.
        m.Exposure += m.Absorbed * dt;
        m.Contact = Exchange(c.Hull, m.Temperature, c.HullCapacity, m.Capacity,
            m.Conductance * dt * m.Integrity) / dt;
        // A live converter channels part of the wall transfer into the irradiated
        // gas. With no neutron flux, only passive cooling of the casing remains.
        var directContact = MathF.Min(m.Contact * Math.Clamp(m.DirectContactFraction, 0, 1), m.Absorbed);
        m.DirectHeat += (m.Absorbed - m.Offered + directContact) * dt;
        c.Hull -= m.Contact * dt / c.HullCapacity;
        m.Temperature += (m.Absorbed - m.Offered + m.Contact) * dt / m.Capacity;
    }

    public static void Settle(NeutronConverterComponent m, float supplied, float dt)
    {
        m.Temperature = Positive(m.Temperature);
        m.Integrity = Math.Clamp(Positive(m.Integrity), 0, 1);
        m.Pending = Positive(m.Pending);
        var used = MathF.Min(m.Pending, Positive(supplied * dt));
        m.Available = m.Pending / dt;
        m.Delivered = used / dt;
        m.DirectHeat += m.Pending - used;
        m.Temperature += (m.Pending - used) / m.Capacity;
        m.Pending = m.Absorbed = m.Contact = m.Offered = 0;

        // Sample before the next coolant packet. Include rejected electricity in
        // the end temperature, and keep updating even if atmos stops ticking.
        var start = m.StepStartTemperature ?? m.Temperature;
        m.StepStartTemperature = null;
        m.TemperatureIntegral += (start + m.Temperature) * 0.5f * dt;
        m.SampleTime += dt;
        if (m.SampleTime > 0 && (m.CoolantInterval > 0 || m.SampleTime >= 1f))
        {
            m.OperatingTemperature = m.TemperatureIntegral / m.SampleTime;
            m.TemperatureIntegral = m.SampleTime = 0;
        }
    }

    public static float RuptureIntensity(FusionChamberComponent c)
    {
        var excess = Positive(c.Hull - Atmospherics.T20C) * c.HullCapacity + Positive(c.Energy);
        var limit = (c.Critical - Atmospherics.T20C) * c.HullCapacity;
        if (limit <= 0)
            return 0;

        var fraction = Math.Clamp(excess / limit, 0, 1);
        return c.MaxRupture * fraction * fraction;
    }

    public static bool CanOutput(GasMixture output) =>
        !output.Immutable && output.Volume > 0 && float.IsFinite(output.Pressure);

    public static float CoolantAmount(GasMixture input, GasMixture output, int branches = 1)
    {
        if (branches <= 0 || ReferenceEquals(input, output) || !CanOutput(input) || !CanOutput(output))
            return 0;

        return Positive(input.TotalMoles / branches);
    }

    public static float HeatGas(NeutronConverterComponent m, GasMixture packet, float capacity)
    {
        var exposure = m.Exposure;
        m.Exposure = 0;
        var direct = Math.Clamp(m.DirectHeat, 0, m.Temperature * m.Capacity);
        m.DirectHeat = 0;
        if (capacity <= 0 || !float.IsFinite(capacity))
            return 0;
        // First exchange heat with the casing, then deposit the interval's unconverted
        // neutron energy directly in the stream. Both transfers debit the same reservoir.
        var casing = m.Temperature - direct / m.Capacity;
        var heat = Exchange(MathF.Min(Atmospherics.Tmax, casing), packet.Temperature,
            m.Capacity, capacity, capacity * m.GasTransfer);
        var room = (Atmospherics.Tmax - packet.Temperature) * capacity;
        // This factor affects heat uptake only. Even a small packet passes in full.
        // Keep excess energy in the shell instead of dumping it into traces of gas.
        var coverage = exposure > 0 ? MathF.Min(1, packet.TotalMoles * (80f / 9.4f) / exposure) : 1;
        heat += Math.Clamp(room - heat, 0, direct * coverage);
        // Amplify the gas temperature rise during neutron capture only. The casing
        // and the cooling readout still account for the actual heat removed.
        var rise = heat / capacity;
        if (exposure > 0)
            rise *= ActiveGasHeatingMultiplier;
        packet.Temperature += rise; // GasMixture clamps the result to Atmospherics.Tmax.
        m.Temperature -= heat / m.Capacity;
        return heat;
    }
}
