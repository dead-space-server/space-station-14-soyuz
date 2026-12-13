// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System;
using System.Numerics;
using Content.Server.DeadSpace._Soyuz.Fusion;
using Content.Shared.Atmos;
using NUnit.Framework;
using static Content.Server.DeadSpace._Soyuz.Fusion.FusionPhysics;

namespace Content.Tests.DeadSpace._Soyuz.Fusion;

[TestFixture]
public sealed class FusionPhysicsTest
{
    private static FusionChamberComponent Hot() => new()
    {
        Field = 100, Energy = 1200, Deuterium = 3, Tritium = 3, Hull = 4500
    };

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

    [TestCase(0, 3, 100, 1200)]
    [TestCase(3, 0, 100, 1200)]
    [TestCase(3, 3, 0, 1200)]
    [TestCase(3, 3, 100, 599)]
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
        Assert.That(c.Power * 30, Is.EqualTo(c.Helium * 800).Within(1e-4));
        c.Energy = float.NaN;
        c.Tritium = float.PositiveInfinity;
        Advance(c, float.NaN, 1);
        Assert.That(float.IsFinite(c.Hull) && float.IsFinite(c.Energy), Is.True);
        Assert.That(c.Burn, Is.Zero);
    }

    [TestCase(0)]
    [TestCase(10)]
    [TestCase(30)]
    public void FullPowerBalance(float accepted)
    {
        var c = Hot();
        var before = c.Energy + c.Hull * c.HullCapacity;
        Advance(c, c.Demand, 1);
        Assert.That(c.Power, Is.EqualTo(400));
        Assert.That(c.Neutrons, Is.EqualTo(360));
        Assert.That(c.Deuterium, Is.EqualTo(2.5f));
        Assert.That(c.Tritium, Is.EqualTo(2.5f));
        Assert.That(c.Helium, Is.EqualTo(0.5f));
        var total = 0f;
        var heat = 0f;
        for (var i = 0; i < 4; i++)
        {
            var m = new NeutronConverterComponent { Temperature = 3500 };
            Capture(c, m, 1);
            Assert.That(m.Contact, Is.Positive);
            Assert.That(m.Absorbed, Is.EqualTo(90));
            Assert.That(m.Offered, Is.EqualTo(30));
            total += m.Offered;
            Settle(m, accepted, 1);
            heat += (m.Temperature - 3500) * m.Capacity;
            Assert.That(m.Delivered, Is.EqualTo(accepted));
            Settle(m, 30, 1);
            Assert.That(m.Delivered, Is.Zero);
        }
        Assert.That(total, Is.EqualTo(120));
        Assert.That(c.Energy + c.Hull * c.HullCapacity + heat + 4 * accepted,
            Is.EqualTo(before + c.Power + c.Load).Within(0.01));
    }

    [Test]
    public void CoolantPressureAndHeat()
    {
        var m = new NeutronConverterComponent { Temperature = 3500 };
        var gas = new GasMixture(1200) { Temperature = 500 };
        gas.SetMoles(Gas.Plasma, 1200);
        var empty = new GasMixture(1200);
        Assert.That(CoolantAmount(m, empty, gas, 1), Is.Zero);
        Assert.That(CoolantAmount(m, gas, gas, 1), Is.Zero);
        Assert.That(CoolantAmount(m, gas, empty, 1), Is.EqualTo(m.MaxFlow));
        var packet = gas.Remove(10);
        var heat = HeatGas(m, packet, 10 * 200 / Mega);
        Assert.That(packet.Temperature, Is.EqualTo(3440).Within(0.1));
        Assert.That(packet.Temperature, Is.LessThan(m.Temperature));
        Assert.That((3500 - m.Temperature) * m.Capacity, Is.EqualTo(heat).Within(0.001));
        Assert.That(Exchange(1000, 2000, 1, 1, 1), Is.Zero);
    }

    [TestCase(30)]
    [TestCase(0)]
    public void DirectHeatingDebitsOnlyCapturedEnergy(float accepted)
    {
        const float dt = 1f / 30;
        var c = Hot();
        c.Burn = c.MaxBurn;
        var m = new NeutronConverterComponent { Temperature = 3400 };
        var before = m.Temperature * m.Capacity + c.Hull * c.HullCapacity;
        Capture(c, m, dt);
        var absorbed = m.Absorbed * dt;
        Settle(m, accepted, dt);
        var gas = new GasMixture(200) { Temperature = 500 };
        gas.SetMoles(Gas.Plasma, m.MaxFlow * dt);
        var capacity = gas.TotalMoles * 200 / Mega;
        var transferred = HeatGas(m, gas, capacity);
        Assert.That(gas.Temperature, Is.InRange(38000, 60000));
        Assert.That(transferred, Is.EqualTo((gas.Temperature - 500) * capacity).Within(0.001));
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
        c.Burn = c.MaxBurn;
        c.Hull = 7000;
        var m = new NeutronConverterComponent();
        m.Temperature = m.Critical;
        Capture(c, m, 1);
        Assert.That(m.Enabled, Is.True);
        Assert.That(m.Offered, Is.EqualTo(m.MaxOutput));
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
        c.Feed = c.TritiumFeed = c.Heater = 100;
        if (!blackout)
            FusionPhysics.Shutdown(c);
        Advance(c, blackout ? 0 : c.Demand, 1);
        Assert.That(c.Energy, Is.GreaterThan(0).And.LessThan(1200));
        Assert.That(c.Hull, Is.GreaterThan(4500));
        Assert.That(c.Burn, Is.Zero);
        Assert.That(c.Heater, Is.EqualTo(blackout ? 100 : 0));
        Assert.That(c.Feed, Is.EqualTo(blackout ? 100 : 0));
        Assert.That(c.TritiumFeed, Is.EqualTo(blackout ? 100 : 0));
        Assert.That(c.Scram, Is.EqualTo(!blackout));
        Assert.That(c.Confinement, Is.EqualTo(blackout ? 0 : 1));
    }

    [Test]
    public void ColdStartAndSustainedOperation()
    {
        const float dt = 1f / 30;
        var c = new FusionChamberComponent { Field = 70, Heater = 100 };
        var modules = new NeutronConverterComponent[4];
        for (var i = 0; i < modules.Length; i++)
            modules[i] = new NeutronConverterComponent();
        var output = 0f;
        var ignition = -1f;
        var nominal = -1f;
        for (var tick = 0; tick < 30 * 1800; tick++)
        {
            if (c.Plasma >= 70)
            {
                c.Heater = 0;
                c.Field = 100;
            }
            var target = c.Heater > 0 ? c.FuelCapacity / 2 : c.FuelCapacity;
            c.Deuterium = MathF.Min(target, c.Deuterium + c.FeedRate * dt);
            c.Tritium = MathF.Min(target, c.Tritium + c.FeedRate * dt);
            c.Helium = MathF.Max(0, c.Helium - c.VentRate * dt);
            Advance(c, c.Demand, dt);
            if (c.Burn > 0 && ignition < 0)
                ignition = tick * dt;
            if (c.Plasma >= c.Optimum && nominal < 0)
            {
                c.Heater = 0;
                nominal = tick * dt;
            }
            output = 0;
            foreach (var m in modules)
            {
                Settle(m, m.Offered, dt);
                output += m.Delivered;
                m.Flow = m.MaxFlow;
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
        Assert.That(modules[0].Outlet, Is.InRange(38000, 42000));
        Assert.That(output - c.Load, Is.InRange(100, 105));
    }

    [TestCase(3, 100)]
    [TestCase(1.5f, 100)]
    public void DetunedHeaterCannotIgnite(float fuel, int field)
    {
        var c = new FusionChamberComponent { Field = field, Heater = 100, Deuterium = fuel, Tritium = fuel };
        for (var i = 0; i < 300; i++)
            Advance(c, c.Demand, 1);
        Assert.That(c.Burn, Is.Zero);
        Assert.That(c.Plasma, Is.LessThan(c.Ignition));
        Assert.That(c.Hull, Is.GreaterThan(293));
    }

    [Test]
    public void ColdFuelCanQuenchAnEarlyRamp()
    {
        var c = new FusionChamberComponent { Field = 100, Energy = 460, Deuterium = 1.5f, Tritium = 1.5f };
        Assert.That(c.Plasma, Is.GreaterThan(c.Ignition));
        for (var i = 0; i < 60; i++)
        {
            c.Deuterium += c.FeedRate / 10;
            c.Tritium += c.FeedRate / 10;
            Advance(c, c.Demand, 0.1f);
        }
        Assert.That(c.Plasma, Is.LessThan(c.Ignition));
        Assert.That(c.Burn, Is.Zero);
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
