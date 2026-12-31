// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System;
using System.Numerics;
using Content.Server.DeadSpace._Soyuz.Fusion;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using NUnit.Framework;
using static Content.Server.DeadSpace._Soyuz.Fusion.FusionPhysics;

namespace Content.Tests.DeadSpace._Soyuz.Fusion;

[TestFixture]
public sealed class FusionPhysicsTest
{
    private static FusionChamberComponent Hot() => new()
    {
        Field = 8, Energy = 1200, Deuterium = 3, Tritium = 3, Feed = 1, TritiumFeed = 1, Hull = 4500
    };

    [Test]
    public void AutomaticColdStartOnFiveMegawattGrid()
    {
        const float dt = 0.05f;
        var c = new FusionChamberComponent { Auto = FusionAutoStage.Filling };
        var externalPeak = 0f;
        for (var i = 0; i < 450 / dt; i++)
        {
            // Four converters at 22% on the chamber's grid, fuel and exhaust connected.
            var local = c.Neutrons * 0.22f;
            Regulate(c, local, dt);
            externalPeak = MathF.Max(externalPeak, c.Demand - local);
            c.Deuterium += c.Feed * dt;
            c.Tritium += c.TritiumFeed * dt;
            Exhaust(c, c.Exhaust * dt, dt);
            Advance(c, MathF.Min(c.Demand, local + 4.9f), dt);
        }

        Assert.That(externalPeak, Is.LessThan(4.66f));
        Assert.That(c.Auto, Is.EqualTo(FusionAutoStage.Running));
        Assert.That(c.Burn, Is.EqualTo(1).Within(0.01));
        Assert.That(c.Heater, Is.Zero);
        Shutdown(c);
        Regulate(c, 0, dt);
        Assert.That(c.Auto, Is.EqualTo(FusionAutoStage.Off));
        Assert.That(c.Feed + c.TritiumFeed, Is.Zero);
    }

    [Test]
    public void GasIndicesAndPadding()
    {
        Assert.That((int) Gas.Helium, Is.EqualTo(18));
        Assert.That((int) Gas.Deuterium, Is.EqualTo(44));
        Assert.That(Enum.GetValues<Gas>().Length, Is.EqualTo(Atmospherics.TotalNumberOfGases));
        var gas = new GasMixture();
        gas.SetMoles(Gas.Deuterium, 12);
        Assert.That(gas.TotalMoles, Is.EqualTo(12));
        Assert.That(gas.GetMoles(Gas.Boracite), Is.Zero);
    }

    [TestCase(0, 3, 8, 1200)]
    [TestCase(3, 0, 8, 1200)]
    [TestCase(3, 3, 0, 1200)]
    [TestCase(3, 3, 8, 0)]
    public void NoIgnition(float d, float t, int field, float energy)
    {
        var c = Hot();
        c.Deuterium = d;
        c.Tritium = t;
        c.Field = field;
        c.Energy = energy;
        Advance(c, c.Demand, 1);
        var m = new NeutronConverterComponent { Temperature = 4000 };
        Capture(c, m, 1);
        Assert.That(c.Burn, Is.Zero);
        Assert.That(m.Pending, Is.Zero);
    }

    [Test]
    public void PairLimitedAndFinite()
    {
        var c = Hot();
        c.Tritium = 0.05f;
        Advance(c, c.Demand, 30);
        Assert.That(c.Helium, Is.EqualTo(0.05f).Within(1e-6));
        Assert.That(c.Tritium, Is.Zero);
        Assert.That(c.Deuterium, Is.EqualTo(2.95f).Within(1e-6));
        Assert.That(c.Power * 30, Is.EqualTo(c.Helium * 400).Within(1e-4));
        c.Energy = float.NaN;
        c.Tritium = float.PositiveInfinity;
        Advance(c, float.NaN, 1);
        Assert.That(float.IsFinite(c.Hull) && float.IsFinite(c.Energy), Is.True);
        Assert.That(c.Burn, Is.Zero);
    }

    [TestCase(0)]
    [TestCase(10)]
    [TestCase(22)]
    public void FullPowerBalance(float accepted)
    {
        var c = Hot();
        c.Burn = c.NominalBurn;
        var before = c.Energy + c.Hull * c.HullCapacity;
        Advance(c, c.Demand, 1);
        Assert.That(c.Power, Is.EqualTo(400));
        Assert.That(c.Neutrons, Is.EqualTo(320));
        Assert.That(c.Deuterium, Is.EqualTo(2f));
        Assert.That(c.Tritium, Is.EqualTo(2f));
        Assert.That(c.Helium, Is.EqualTo(1f));
        var total = 0f;
        var heat = 0f;
        for (var i = 0; i < 4; i++)
        {
            var m = new NeutronConverterComponent { Temperature = 1100 };
            Capture(c, m, 1);
            Assert.That(m.Contact, Is.Positive);
            Assert.That(m.Absorbed, Is.EqualTo(80));
            Assert.That(m.Offered, Is.EqualTo(22));
            total += m.Offered;
            Settle(m, accepted, 1);
            heat += (m.Temperature - 1100) * m.Capacity;
            Assert.That(m.Delivered, Is.EqualTo(accepted));
            Settle(m, 22, 1);
            Assert.That(m.Delivered, Is.Zero);
        }
        Assert.That(total, Is.EqualTo(88));
        Assert.That(c.Energy + c.Hull * c.HullCapacity + heat + 4 * accepted,
            Is.EqualTo(before + c.Power + c.Load).Within(0.01));
    }

    [TestCase(0.1f, 9.5f, 8.8f)]
    [TestCase(1f, 9.5f, 88f)]
    [TestCase(2f, 12f, 176f)]
    [TestCase(3f, 14f, 264f)]
    public void StandardOutputScalesWithActualBurn(float burn, float field, float gross)
    {
        var c = Hot();
        c.Field = field;
        c.Burn = burn;
        var supplied = 0f;
        foreach (var _ in c.Slots)
        {
            var m = new NeutronConverterComponent { Temperature = 1100 };
            Capture(c, m, 1);
            Settle(m, m.Offered, 1);
            supplied += m.Delivered;
        }

        Assert.That(supplied, Is.EqualTo(gross).Within(0.001f));
        var net = supplied - c.Demand;
        Assert.That(net, Is.EqualTo(gross - 11 * burn - 5 * MathF.Pow(field / 8, 2)).Within(0.001f));
    }

    [TestCase(FusionInsert.Standard, 22f)]
    [TestCase(FusionInsert.Efficient, 28f)]
    [TestCase(FusionInsert.Thermal, 11f)]
    [TestCase(FusionInsert.Reinforced, 15f)]
    public void ConverterOutputTracksFlux(FusionInsert insert, float reference)
    {
        var c = Hot();
        var m = new NeutronConverterComponent { Insert = insert, Temperature = 1100 };
        c.Burn = c.NominalBurn;
        Capture(c, m, 1);
        Assert.That(m.Offered, Is.EqualTo(reference));
        Settle(m, reference, 1);
        m = new NeutronConverterComponent { Insert = insert, Temperature = 1100 };
        c.Burn *= 1.5f;
        Capture(c, m, 1);
        Assert.That(m.Absorbed, Is.EqualTo(120));
        Assert.That(m.Offered, Is.EqualTo(reference * 1.5f));
        Settle(m, 1000, 1);
        Assert.That(m.Delivered, Is.EqualTo(reference * 1.5f));
    }

    [TestCase(FusionInsert.Standard)]
    [TestCase(FusionInsert.Efficient)]
    [TestCase(FusionInsert.Reinforced)]
    [TestCase(FusionInsert.Thermal)]
    public void CoolingImprovesEveryInsert(FusionInsert insert)
    {
        var nominal = ConverterEfficiency(insert, 1100);
        var cold = ConverterEfficiency(insert, 300);
        var hot = ConverterEfficiency(insert, 4500);
        Assert.That(cold, Is.GreaterThan(nominal).And.LessThan(1f));
        Assert.That(hot, Is.Positive.And.LessThan(nominal));
        Assert.That(ConverterEfficiency(insert, 0), Is.InRange(cold, 0.60001f));
    }

    [Test]
    public void ConverterUsesMeanCasingTemperatureBetweenPackets()
    {
        var c = Hot();
        c.Burn = 1;
        c.Hull = 900;
        var m = new NeutronConverterComponent { Temperature = 1100 };
        Capture(c, m, 0.25f);
        Settle(m, 0, 0.25f);
        var mid = m.Temperature;
        Capture(c, m, 0.5f);
        Assert.That(m.Offered, Is.EqualTo(22));
        m.CoolantInterval = 0.75f;
        Settle(m, m.Offered, 0.5f);
        var mean = (1100 + mid) / 6 + (mid + m.Temperature) / 3;
        Assert.That(m.OperatingTemperature, Is.EqualTo(mean).Within(0.001f));
        Assert.That(m.Efficiency, Is.LessThan(0.275f));
        Assert.That(m.SampleTime, Is.Zero);
    }

    [TestCase(900f, 200f, 70f)]
    [TestCase(900f, 600f, 72f)]
    [TestCase(500f, 200f, 90f)]
    public void CoolantChangesNetOutput(float inlet, float specificHeat, float expectedNet)
    {
        const float dt = 1f / 30;
        const int steps = 18;
        const float moles = 450f * steps * dt;
        var c = Hot();
        c.Field = 9.5f;
        c.Burn = 1;
        var m = new NeutronConverterComponent { Temperature = inlet };
        // One of four equally loaded modules at steady wall heat flux.
        var contact = (c.Power - c.Neutrons + c.Demand) / 4;
        for (var cycle = 0; cycle < 100; cycle++)
        {
            for (var step = 0; step < steps; step++)
            {
                c.Hull = m.Temperature + contact / m.Conductance;
                Capture(c, m, dt);
                m.CoolantInterval = step == steps - 1 ? steps * dt : 0;
                Settle(m, m.Offered, dt);
            }
            var gas = new GasMixture(1200) { Temperature = inlet };
            gas.SetMoles(specificHeat == 600 ? Gas.Frezon : Gas.Plasma, moles);
            HeatGas(m, gas, moles * specificHeat / Mega);
        }
        Assert.That(4 * m.Delivered - c.Demand, Is.EqualTo(expectedNet).Within(0.5f));
    }

    [Test]
    public void EquipmentChangesOperatingPoint()
    {
        var c = Hot();
        c.Coil = FusionCoil.Reinforced;
        c.Deuterium = c.Tritium = c.FuelCapacity;
        Assert.That(c.FuelCapacity, Is.GreaterThan(3));
        c.Burn = c.NominalBurn;
        Advance(c, c.Demand, 1);
        Assert.That(c.Burn, Is.EqualTo(c.NominalBurn));

        var insulated = Hot();
        insulated.Lining = FusionLining.Composite;
        insulated.Burn = insulated.NominalBurn;
        Advance(insulated, insulated.Demand, 1);
        Assert.That(insulated.HeatMargin, Is.Positive);
        var plated = Hot();
        var reference = Hot();
        reference.Energy = plated.Energy = 600;
        Advance(reference, reference.Demand, 1);
        plated.Lining = FusionLining.Beryllium;
        Advance(plated, plated.Demand, 1);
        Assert.That(plated.Power, Is.EqualTo(reference.Power * 1.08f).Within(0.001));
        plated.Lining = FusionLining.Tungsten;
        Assert.That(plated.Critical, Is.GreaterThan(8000));

        var coils = Hot();
        coils.Coil = FusionCoil.Superconducting;
        coils.Hull = 5500;
        Assert.That(coils.Demand, Is.LessThan(5));
        Advance(coils, coils.Demand, 1);
        Assert.That(coils.Confinement, Is.LessThan(1));
    }

    [Test]
    public void IndependentValvesCanExceedTheReferenceCharge()
    {
        var c = new FusionChamberComponent { Feed = 1000, TritiumFeed = 0.25f };
        var pipe = new GasMixture(1000);
        pipe.SetMoles(Gas.Deuterium, 1100);
        pipe.SetMoles(Gas.Tritium, 0.1f);
        c.Deuterium += Intake(pipe, Gas.Deuterium, c.Feed, 1, ref c.RemainderD);
        c.Tritium += Intake(pipe, Gas.Tritium, c.TritiumFeed, 1, ref c.RemainderT);
        Assert.That(c.Deuterium, Is.EqualTo(1000));
        Assert.That(c.Tritium, Is.EqualTo(0.1f));
        Assert.That(pipe.GetMoles(Gas.Deuterium), Is.EqualTo(100));
        Assert.That(pipe.GetMoles(Gas.Tritium), Is.Zero);
        Assert.That(c.Density, Is.GreaterThan(1));
        Advance(c, 0, 1);
        Assert.That(c.Burn, Is.Zero);
        Assert.That(c.Plasma, Is.Zero);
        pipe.SetMoles(Gas.Tritium, 1);
        Assert.That(Intake(pipe, Gas.Tritium, c.TritiumFeed, 1, ref c.RemainderT), Is.EqualTo(0.25f));
    }

    [Test]
    public void ClosingValvesLeavesFuelForTheReaction()
    {
        var c = Hot();
        c.Feed = c.TritiumFeed = 0;
        c.Burn = c.NominalBurn;
        Advance(c, c.Demand, 0.25f);
        Assert.That(c.Burn, Is.EqualTo(1));
        Assert.That(c.Deuterium, Is.EqualTo(2.75f));
        Assert.That(c.Tritium, Is.EqualTo(2.75f));
        Shutdown(c);
        Advance(c, c.Demand, 0.25f);
        Assert.That(c.Burn, Is.Zero);
    }

    [Test]
    public void NumericControlsScaleWithInput()
    {
        var c = Hot();
        c.Field = 16;
        c.Heater = 500;
        Assert.That(c.Demand, Is.EqualTo(520));
        Assert.That(FusionControlMessage.Valid(0), Is.True);
        Assert.That(FusionControlMessage.Valid(500), Is.True);
        Assert.That(FusionControlMessage.Valid(float.NaN), Is.False);
        Assert.That(FusionControlMessage.Valid(float.PositiveInfinity), Is.False);
        Assert.That(FusionControlMessage.Valid(-1), Is.False);
        var m = new NeutronConverterComponent { Temperature = 1000, DirectHeat = 80 };
        var gas = new GasMixture(1200) { Temperature = 500 };
        gas.SetMoles(Gas.Plasma, 5);
        HeatGas(m, gas, 0.001f);
        Assert.That(gas.Temperature, Is.GreaterThan(60000));
    }

    [Test]
    public void HotReturnAllowsFlowAndSmallPacketsRespectAtmosLimit()
    {
        var c = Hot();
        c.Burn = c.NominalBurn;
        var m = new NeutronConverterComponent { Temperature = 3400 };
        var inlet = new GasMixture(200) { Temperature = 300 };
        var outlet = new GasMixture(200) { Temperature = 40000 };
        inlet.SetMoles(Gas.Plasma, 10);
        outlet.SetMoles(Gas.Plasma, 10);
        Capture(c, m, 1);
        Settle(m, m.Offered, 1);
        Assert.That(CoolantAmount(inlet, outlet), Is.EqualTo(10f).Within(0.001f));
        inlet.SetMoles(Gas.Plasma, 1);
        var packet = inlet.Remove(CoolantAmount(inlet, outlet));
        var before = m.Temperature;
        var heat = HeatGas(m, packet, packet.TotalMoles * 200 / Mega);
        Assert.That(packet.Temperature, Is.EqualTo(Atmospherics.Tmax));
        Assert.That(heat, Is.EqualTo((before - m.Temperature) * m.Capacity).Within(0.001f));
        Assert.That(CoolantAmount(inlet, outlet), Is.Zero);
    }

    [Test]
    public void SharedInletDeliversTheWholePumpBatch()
    {
        var inlet = new GasMixture(1200) { Temperature = 300 };
        var outlet = new GasMixture(1200) { Temperature = 40000 };
        inlet.SetMoles(Gas.Plasma, 200);
        outlet.SetMoles(Gas.Plasma, 200);
        for (var remaining = 4; remaining > 0; remaining--)
        {
            var packet = inlet.Remove(CoolantAmount(inlet, outlet, remaining));
            Assert.That(packet.TotalMoles, Is.EqualTo(50).Within(0.001f));
        }

        Assert.That(inlet.TotalMoles, Is.Zero.Within(0.001f));
    }

    [Test]
    public void CoolantPressureAndHeat()
    {
        var m = new NeutronConverterComponent { Temperature = 3500 };
        var gas = new GasMixture(1200) { Temperature = 500 };
        gas.SetMoles(Gas.Plasma, 1200);
        var empty = new GasMixture(1200);
        Assert.That(CoolantAmount(empty, gas), Is.Zero);
        Assert.That(CoolantAmount(gas, gas), Is.Zero);
        Assert.That(CoolantAmount(gas, empty), Is.EqualTo(1200f));
        var packet = gas.Remove(10);
        var heat = HeatGas(m, packet, 10 * 200 / Mega);
        Assert.That(packet.Temperature, Is.EqualTo(3440).Within(0.1));
        Assert.That(packet.Temperature, Is.LessThan(m.Temperature));
        Assert.That((3500 - m.Temperature) * m.Capacity, Is.EqualTo(heat).Within(0.001));
        Assert.That(Exchange(1000, 2000, 1, 1, 1), Is.Zero);
    }

    [TestCase(22)]
    [TestCase(0)]
    public void DirectHeatingDebitsOnlyCapturedEnergy(float accepted)
    {
        const float dt = 1f / 30;
        var c = Hot();
        c.Burn = c.NominalBurn;
        var m = new NeutronConverterComponent { Temperature = 3400 };
        var before = m.Temperature * m.Capacity + c.Hull * c.HullCapacity;
        Capture(c, m, dt);
        var absorbed = m.Absorbed * dt;
        Settle(m, accepted, dt);
        var gas = new GasMixture(200) { Temperature = 500 };
        gas.SetMoles(Gas.Plasma, 450f * dt);
        var capacity = gas.TotalMoles * 200 / Mega;
        var transferred = HeatGas(m, gas, capacity);
        Assert.That(transferred, Is.Positive);
        Assert.That(gas.Temperature, Is.EqualTo(500 + 16 * transferred / capacity).Within(0.01f));
        Assert.That(c.Hull * c.HullCapacity + m.Temperature * m.Capacity + transferred + m.Delivered * dt,
            Is.EqualTo(before + absorbed).Within(0.002));
        Assert.That(m.DirectHeat, Is.Zero);
    }

    [Test]
    public void RuptureDependsOnStoredHeat()
    {
        var c = new FusionChamberComponent { Hull = Atmospherics.T20C };
        Assert.That(RuptureIntensity(c), Is.Zero);
        c.Hull = c.Warning;
        Assert.That(RuptureIntensity(c), Is.GreaterThan(0).And.LessThan(30000));
        c.Hull = c.Critical;
        Assert.That(RuptureIntensity(c), Is.EqualTo(30000));
    }

    [Test]
    public void HotConverterStaysEnabledUntilManuallyDisabled()
    {
        var c = Hot();
        c.Burn = c.NominalBurn;
        c.Hull = 7000;
        var m = new NeutronConverterComponent();
        m.Temperature = m.Critical;
        Capture(c, m, 1);
        Assert.That(m.Enabled, Is.True);
        Assert.That(m.Offered, Is.EqualTo(22f / 3).Within(0.001f));
        Assert.That(m.Contact, Is.Positive);
        Settle(m, m.Offered, 1);
        m.Enabled = false;
        Capture(c, m, 1);
        Assert.That(m.Absorbed, Is.Zero);
        Assert.That(m.Offered, Is.Zero);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void OnlyManualQuenchResetsControls(bool blackout)
    {
        var c = Hot();
        c.Feed = c.TritiumFeed = 3;
        c.Heater = 9;
        if (!blackout)
            FusionPhysics.Shutdown(c);
        Advance(c, blackout ? 0 : c.Demand, 1);
        Assert.That(c.Energy, Is.GreaterThan(0).And.LessThan(1200));
        Assert.That(c.Hull, Is.GreaterThan(4500));
        Assert.That(c.Burn, Is.Zero);
        Assert.That(c.Heater, Is.EqualTo(blackout ? 9 : 0));
        Assert.That(c.Feed, Is.EqualTo(blackout ? 3 : 0));
        Assert.That(c.TritiumFeed, Is.EqualTo(blackout ? 3 : 0));
        Assert.That(c.Scram, Is.EqualTo(!blackout));
        Assert.That(c.Confinement, Is.EqualTo(blackout ? 0 : 1));
    }

    [Test]
    public void ColdStartAndSustainedOperation()
    {
        const float dt = 1f / 30;
        var c = new FusionChamberComponent { Field = 5, Heater = 25, Exhaust = 1.1f, Deuterium = 1.5f, Tritium = 1.5f };
        var pipe = new GasMixture(10000);
        pipe.SetMoles(Gas.Deuterium, 2500);
        pipe.SetMoles(Gas.Tritium, 4000);
        var modules = new NeutronConverterComponent[4];
        for (var i = 0; i < modules.Length; i++)
            modules[i] = new NeutronConverterComponent();
        var output = 0f;
        var ignition = -1f;
        var nominal = -1f;
        for (var tick = 0; tick < 30 * 1800; tick++)
        {
            switch (tick)
            {
                case 35 * 30:
                    c.Field = 6;
                    c.Feed = c.TritiumFeed = 0.15f;
                    break;
                case 75 * 30:
                    c.Field = 7.6f;
                    c.Feed = c.TritiumFeed = 0.5f;
                    c.Heater = 0;
                    break;
                case 110 * 30:
                    c.Field = 9.5f;
                    c.Feed = c.TritiumFeed = 1;
                    break;
            }
            c.Deuterium += Intake(pipe, Gas.Deuterium, c.Feed, dt, ref c.RemainderD);
            c.Tritium += Intake(pipe, Gas.Tritium, c.TritiumFeed, dt, ref c.RemainderT);
            Exhaust(c, float.MaxValue, dt);
            Advance(c, c.Demand, dt);
            if (c.Burn > 0.01f && ignition < 0)
                ignition = tick * dt;
            if (c.Burn >= c.NominalBurn && nominal < 0)
                nominal = tick * dt;
            output = 0;
            foreach (var m in modules)
            {
                Settle(m, m.Offered, dt);
                output += m.Delivered;
                m.Flow = 9.4f;
                var gas = new GasMixture(1200) { Temperature = 500 };
                gas.SetMoles(Gas.Plasma, m.Flow * dt);
                HeatGas(m, gas, m.Flow * dt * 200 / Mega);
                m.Outlet = gas.Temperature;
                Capture(c, m, dt);
            }
        }
        TestContext.Out.WriteLine($"Ignition {ignition:F1} s, nominal {nominal:F1} s, hull {c.Hull:F0} K, module {modules[0].Temperature:F0} K, net {output - c.Load:F2} MW");
        Assert.That(ignition, Is.GreaterThan(0).And.LessThan(180));
        Assert.That(nominal, Is.GreaterThan(ignition).And.LessThan(300));
        Assert.That(c.Hull, Is.InRange(3500, 5000));
        Assert.That(modules[0].Temperature, Is.InRange(3000, 4000));
        Assert.That(modules[0].Outlet, Is.EqualTo(Atmospherics.Tmax));
        Assert.That(c.Burn, Is.EqualTo(1).Within(0.001));
        Assert.That(c.Deuterium, Is.EqualTo(c.Tritium).Within(0.005f));
        // A 9.4 mol/s loop is much hotter than the reference cooling loop.
        Assert.That(output - c.Load, Is.InRange(19f, 35f));
    }

    [TestCase(3, 8)]
    [TestCase(1.5f, 8)]
    public void DetunedHeaterCannotIgnite(float fuel, int field)
    {
        var c = new FusionChamberComponent { Field = field, Heater = 9, Deuterium = fuel, Tritium = fuel, Feed = 1, TritiumFeed = 1 };
        for (var i = 0; i < 300; i++)
            Advance(c, c.Demand, 1);
        Assert.That(c.Burn, Is.Zero);
        Assert.That(c.Plasma, Is.Zero);
        Assert.That(c.Hull, Is.GreaterThan(293));
    }

    [Test]
    public void HotterAndDenserChargesNeedMoreField()
    {
        var c = Hot();
        Assert.That(c.RequiredField, Is.EqualTo(8).Within(0.001f));
        c.Energy *= 1.5f;
        Assert.That(c.RequiredField, Is.GreaterThan(8));
        Advance(c, c.Demand, 0.1f);
        Assert.That(c.Confinement, Is.LessThan(1));
        var hotField = c.RequiredField;
        var hotTemperature = c.Plasma;
        c.Deuterium += 3;
        c.Tritium += 3;
        Assert.That(c.Plasma, Is.LessThan(hotTemperature));
        Assert.That(c.RequiredField, Is.GreaterThan(hotField));
    }

    [Test]
    public void SustainedOverdriveNeedsMoreFieldAndCooling()
    {
        const float dt = 1f / 30;
        var c = Hot();
        c.Burn = 1;
        var previousHeat = 0f;
        var previousField = 0f;
        for (var feed = 1f; feed <= 6; feed += 0.5f)
        {
            c.Field = 9.5f + 3 * (feed - 1);
            c.Exhaust = feed + 0.1f;
            for (var tick = 0; tick < 60 * 30; tick++)
            {
                // Isolate the plasma balance with sufficient fuel, power and wall cooling.
                c.Hull = 4500;
                c.Deuterium += feed * dt;
                c.Tritium += feed * dt;
                Exhaust(c, float.MaxValue, dt);
                Advance(c, c.Demand, dt);
            }

            Assert.That(c.Burn, Is.EqualTo(feed).Within(0.01f));
            Assert.That(c.RequiredField, Is.GreaterThan(previousField));
            Assert.That(c.Heat, Is.GreaterThan(previousHeat));
            previousField = c.RequiredField;
            previousHeat = c.Heat;
            if (feed == 1)
                Assert.That(c.Plasma, Is.EqualTo(100f).Within(1f));
            if (feed == 4)
                Assert.That(c.Plasma, Is.InRange(150f, 160f));
        }

        Assert.That(c.Plasma, Is.InRange(170f, 185f));
        Assert.That(c.RequiredField, Is.GreaterThan(22f));
    }

    [Test]
    public void SupplyStepOvershootsThenSettles()
    {
        const float dt = 1f / 30;
        var c = Hot();
        c.Field = 10;
        c.Burn = 1;
        c.Exhaust = 1.2f;
        var peak = 0f;
        var trough = float.MaxValue;
        for (var i = 0; i < 90 * 30; i++)
        {
            c.Deuterium += 0.75f * dt;
            c.Tritium += 0.75f * dt;
            Exhaust(c, float.MaxValue, dt);
            Advance(c, c.Demand, dt);
            if (c.Burn < 0.75f)
                trough = MathF.Min(trough, c.Burn);
            else if (trough < 0.75f)
                peak = MathF.Max(peak, c.Burn);
        }
        Assert.That(trough, Is.LessThan(0.74f));
        Assert.That(peak, Is.GreaterThan(0.75f));
        Assert.That(c.Burn, Is.EqualTo(0.75f).Within(0.002f));
    }

    [Test]
    public void ReactivityDependsOnTemperatureAndAvailablePairs()
    {
        var cold = Hot();
        cold.BurnResponseTime = 0;
        cold.Energy = 240; // 20 MK.
        var warm = Hot();
        warm.BurnResponseTime = 0;
        warm.Energy = 960;
        Advance(cold, cold.Demand, 1);
        Advance(warm, warm.Demand, 1);
        Assert.That(cold.Burn, Is.Positive);
        Assert.That(warm.Burn, Is.GreaterThan(2 * cold.Burn));
        Assert.That(cold.HeatMargin, Is.Negative);
        Assert.That(warm.HeatMargin, Is.Positive);

        var balanced = Hot();
        var skewed = Hot();
        balanced.Energy = skewed.Energy = 900;
        balanced.Deuterium = balanced.Tritium = 1.5f;
        skewed.Deuterium = 2.5f;
        skewed.Tritium = 0.5f;
        Advance(balanced, balanced.Demand, 1);
        Advance(skewed, skewed.Demand, 1);
        Assert.That(balanced.Burn, Is.Positive);
        Assert.That(skewed.Burn, Is.EqualTo(balanced.Burn * 1.25f / 2.25f).Within(1e-5f));
        Assert.That(skewed.Stability, Is.LessThan(balanced.Stability));
    }

    [Test]
    public void HeliumAndDamageReduceSelfHeating()
    {
        var clean = Hot();
        var ash = Hot();
        var damaged = Hot();
        clean.BurnResponseTime = ash.BurnResponseTime = damaged.BurnResponseTime = 0;
        ash.Helium = ash.FuelCapacity;
        damaged.Integrity = 0.5f;
        Advance(clean, clean.Demand, 1);
        Advance(ash, ash.Demand, 1);
        Advance(damaged, damaged.Demand, 1);
        Assert.That(clean.HeatMargin, Is.EqualTo(0).Within(1e-4));
        Assert.That(ash.Burn, Is.EqualTo(clean.Burn / 2));
        Assert.That(ash.HeatMargin, Is.Negative);
        Assert.That(damaged.Heat, Is.GreaterThan(clean.Heat));
        Assert.That(damaged.HeatMargin, Is.Negative);
    }

    [TestCase(110, 2f, 1f, 0f)]
    [TestCase(120, 2f, 1f, 0f)]
    [TestCase(150, 2f, 1f, 0.3f)]
    [TestCase(150, 1.1f, 1f, 0.1f)]
    [TestCase(150, 0.4f, 0.4f, 0f)]
    [TestCase(150, 0f, 0f, 0f)]
    public void ExhaustSharesOutletAndConservesFuel(int setting, float room, float helium, float loss)
    {
        var c = Hot();
        c.Exhaust = setting / 100f;
        c.Burn = c.Helium = 1f;
        c.Tritium = 1;
        var vent = Exhaust(c, room, 1);
        Assert.That(vent.Helium, Is.EqualTo(helium).Within(1e-5));
        Assert.That(vent.Deuterium + vent.Tritium, Is.EqualTo(loss).Within(1e-5));
        Assert.That(c.FuelLoss, Is.EqualTo(loss).Within(1e-5));
        Assert.That(vent.Deuterium, Is.EqualTo(3 * vent.Tritium).Within(1e-5));
        Assert.That(c.Deuterium + vent.Deuterium, Is.EqualTo(3).Within(1e-5));
        Assert.That(c.Tritium + vent.Tritium, Is.EqualTo(1).Within(1e-5));
        Assert.That(c.Helium + vent.Helium, Is.EqualTo(1f).Within(1e-5));
    }

    [Test]
    public void OnlyOneOrientedContact()
    {
        for (var i = 0; i < 4; i++)
        {
            var normal = Directions[i];
            for (var j = 0; j < 4; j++)
                Assert.That(Fits(normal * 3, -normal, j), Is.EqualTo(i == j));
            Assert.That(Fits(normal * 3, normal, i), Is.False);
            Assert.That(Fits(normal * 2, -normal, i), Is.False);
            Assert.That(Fits(Vector2.Zero, -normal, i), Is.False);
        }
    }
}
