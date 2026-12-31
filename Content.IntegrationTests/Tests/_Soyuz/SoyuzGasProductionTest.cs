// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Atmos;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;

namespace Content.IntegrationTests.Tests._Soyuz;

public sealed class SoyuzGasProductionTest
{
    [Test]
    public async Task RecipesFinishAtLowAndHighPressure()
    {
        await using var pair = await PoolManager.GetServerClient();
        var atmos = pair.Server.System<AtmosphereSystem>();
        await pair.Server.WaitAssertion(() =>
        {
            // Negative limits are upper bounds. 0 means no temperature restriction.
            (Gas Product, int Limit, int Output, Gas First, int A, Gas? Second, int B)[] recipes =
            [
                (Gas.Kryoxide, -220, 2, Gas.Oxygen, 2, Gas.CarbonDioxide, 1),
                (Gas.Etherite, -250, 2, Gas.Nitrogen, 2, Gas.Plasma, 1),
                (Gas.Isoflux, -250, 2, Gas.CarbonDioxide, 2, Gas.Plasma, 1),
                (Gas.Resonite, 0, 2, Gas.Kryoxide, 1, Gas.Etherite, 1),
                (Gas.Pyroxite, 350, 2, Gas.Kryoxide, 1, Gas.Plasma, 1),
                (Gas.Coronite, 0, 2, Gas.Resonite, 2, Gas.NitrousOxide, 1),
                (Gas.Gravion, 0, 2, Gas.Nitrogen, 2, Gas.Isoflux, 1),
                (Gas.Radion, 0, 2, Gas.Resonite, 2, Gas.Tritium, 1),
                (Gas.QuartzGas, -180, 2, Gas.Kryoxide, 1, Gas.Iney, 1),
                (Gas.ImpulseGas, 0, 2, Gas.Etherite, 1, Gas.Fixirium, 1),
                (Gas.Iney, -220, 1, Gas.WaterVapor, 1, null, 0),
                (Gas.Diborane, 350, 2, Gas.Boracite, 1, Gas.Plasma, 1),
                (Gas.GammaGas, 350, 1, Gas.Radion, 1, Gas.Plasma, 1),
                (Gas.Forsazh, 0, 2, Gas.Etherite, 1, Gas.NitrousOxide, 1),
                (Gas.Sumrak, 0, 2, Gas.CarbonDioxide, 2, Gas.Etherite, 1),
                (Gas.Lumin, 0, 2, Gas.Oxygen, 2, Gas.Etherite, 1),
                (Gas.Lazarus, -250, 2, Gas.Hilium, 2, Gas.Resonite, 1),
                (Gas.Chromatin, 0, 2, Gas.Lumin, 1, Gas.WaterVapor, 1),
                (Gas.Tlec, 400, 1, Gas.Detonite, 1, Gas.Tritium, 1),
                (Gas.Detonite, 350, 1, Gas.Pyroxite, 2, Gas.Resonite, 1),
                (Gas.Boracite, 0, 1, Gas.Kryoxide, 1, Gas.Isoflux, 1),
            ];

            foreach (var (product, limit, output, first, a, second, b) in recipes)
            {
                GasMixture Batch(float volume, float temperature)
                {
                    var mix = new GasMixture(volume) { Temperature = temperature };
                    mix.SetMoles(first, a * 10);
                    if (second is { } gas)
                        mix.SetMoles(gas, b * 10);
                    return mix;
                }

                if (limit != 0)
                {
                    var outside = Batch(1000f, Math.Abs(limit) - Math.Sign(limit));
                    atmos.React(outside, null);
                    Assert.That(outside.GetMoles(product), Is.Zero, product.ToString());
                }

                foreach (var volume in new[] { 10_000f, 10f })
                {
                    var temperature = limit == 0 ? Atmospherics.T20C : Math.Abs(limit);
                    var mix = Batch(volume, temperature);
                    for (var i = 0; i < 50; i++)
                        atmos.React(mix, null);

                    // The first pass produces 5 moles of Coronite, boosting the remaining 15 by 20%.
                    var expected = product == Gas.Coronite ? 23 : output * 10;
                    Assert.That(mix.GetMoles(product), Is.EqualTo(expected).Within(0.001f), product.ToString());
                    Assert.That(mix.TotalMoles, Is.EqualTo(mix.GetMoles(product)).Within(0.001f), product.ToString());
                    Assert.That(mix.Temperature, Is.EqualTo(temperature).Within(0.001f), product.ToString());
                }
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OtherReactionsAndProductionBonuses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var atmos = pair.Server.System<AtmosphereSystem>();
        await pair.Server.WaitAssertion(() =>
        {
            var fixirium = new GasMixture(1000f) { Temperature = 180f };
            fixirium.SetMoles(Gas.Oxygen, 100f);
            fixirium.SetMoles(Gas.CarbonDioxide, 50f);
            fixirium.SetMoles(Gas.Tritium, 1f);
            atmos.React(fixirium, null);
            Assert.That(fixirium.GetMoles(Gas.Fixirium), Is.Positive);
            Assert.That(fixirium.GetMoles(Gas.Kryoxide), Is.Zero);

            var mix = new GasMixture(1000f) { Temperature = Atmospherics.T20C };
            mix.SetMoles(Gas.Etherite, 10f);
            mix.SetMoles(Gas.Oxygen, 30f);
            mix.SetMoles(Gas.Coronite, 5f);
            mix.SetMoles(Gas.Forsazh, 5f);
            atmos.React(mix, null);
            Assert.That(mix.GetMoles(Gas.Lumin), Is.EqualTo(12f).Within(0.001f));
            Assert.That(mix.GetMoles(Gas.Oxygen), Is.EqualTo(20f));
            Assert.That(mix.GetMoles(Gas.Etherite), Is.EqualTo(5f));

            var tlec = new GasMixture(1000f) { Temperature = 400f };
            tlec.SetMoles(Gas.Detonite, 10f);
            tlec.SetMoles(Gas.Tritium, 10f);
            tlec.SetMoles(Gas.Coronite, 5f);
            atmos.React(tlec, null);
            Assert.That(tlec.GetMoles(Gas.Tlec), Is.EqualTo(1f).Within(0.001f));
        });
        await pair.CleanReturnAsync();
    }
}
