// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server.Disease.Virus;
using Content.Goobstation.Shared.Disease.Virus;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Goobstation.Disease;

[TestFixture]
public sealed class VirusTest
{
    private const string Host = "MobHuman";

    /// <summary>
    /// Runs every symptom, and every simple disease, at its last stage on a human for a while.
    /// Catches symptom behaviours that throw, including when the host dies or is deleted by one.
    /// </summary>
    [Test]
    public async Task AllVirusesRunTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.ResolveDependency<IEntityManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var virusSys = entMan.System<VirusSystem>();

        var strains = new List<VirusStrain>();
        foreach (var symptom in proto.EnumeratePrototypes<VirusSymptomPrototype>())
        {
            strains.Add(new VirusStrain { Symptoms = { new VirusSymptomEntry(symptom.ID) } });
        }

        foreach (var ent in proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (ent.Abstract || ent.ID == VirusSystem.AdvancedVirusPrototype.Id
                || !ent.TryGetComponent<VirusComponent>(out _, entMan.ComponentFactory))
                continue;

            strains.Add(new VirusStrain { Preset = ent.ID });
        }

        Assert.That(strains, Is.Not.Empty);

        var hosts = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            var x = 0;
            foreach (var strain in strains)
            {
                // Spread far apart so they don't infect each other.
                var host = entMan.SpawnEntity(Host, new MapCoordinates(x * 20, 0, map.MapId));
                x++;
                hosts.Add(host);

                Assert.That(virusSys.TryInfect(host, strain, true), $"Couldn't infect with {strain.GetId()}");
                foreach (var virus in virusSys.GetViruses(host))
                {
                    virusSys.SetStage(host, virus, virus.Comp.MaxStages);
                }
            }
        });

        // 60 seconds: 30 virus ticks, so most random symptom effects get a chance to fire.
        await pair.RunSeconds(60);

        await server.WaitPost(() =>
        {
            foreach (var host in hosts)
            {
                if (!entMan.Deleted(host))
                    entMan.DeleteEntity(host);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Culture bottles should spawn filled with blood carrying their virus.
    /// </summary>
    [Test]
    public async Task CultureBottlesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.ResolveDependency<IEntityManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var solutionSys = entMan.System<SharedSolutionContainerSystem>();

        var bottles = proto.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && p.TryGetComponent<VirusCultureComponent>(out _, entMan.ComponentFactory))
            .Select(p => p.ID)
            .ToList();

        Assert.That(bottles, Is.Not.Empty);

        await server.WaitAssertion(() =>
        {
            foreach (var id in bottles)
            {
                var bottle = entMan.SpawnEntity(id, map.MapCoords);
                var culture = entMan.GetComponent<VirusCultureComponent>(bottle);

                Assert.That(solutionSys.TryGetSolution(bottle, culture.Solution, out _, out var solution), $"{id} has no solution");
                var viruses = solution!.Contents
                    .SelectMany(r => r.Reagent.Data ?? new())
                    .OfType<VirusData>()
                    .SelectMany(d => d.Viruses)
                    .ToList();

                Assert.That(viruses, Is.Not.Empty, $"{id} has no virus in its blood");
                entMan.DeleteEntity(bottle);
            }
        });

        await pair.CleanReturnAsync();
    }
}
