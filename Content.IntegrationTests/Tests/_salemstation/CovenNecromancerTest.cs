using System.Linq;
using Content.Server.CovenNecromancy;
using Content.Server.Antag.Components;
using Content.Server.CovenRule;
using Content.Server.Zombies;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CovenMember;
using Content.Shared.CovenNecromancy;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Zombies;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._salemstation;

[TestFixture]
public sealed class CovenNecromancerTest
{
    [Test]
    public async Task RaiseAndInfection()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var mobState = server.System<MobStateSystem>();
        var actions = server.System<SharedActionsSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var necromancer = entities.AddComponent<CovenNecromancerComponent>(caster);
            var action = necromancer.RaiseZombieAction!.Value;
            var actionComp = entities.GetComponent<ActionComponent>(action);
            Assert.That(actionComp.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(180)));

            var living = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var invalid = new CovenRaiseZombieActionEvent { Target = living };
            actions.PerformAction((caster, null), (action, actionComp), invalid);
            Assert.That(invalid.Handled, Is.False);
            Assert.That(actionComp.Cooldown, Is.Null);

            var corpse = entities.SpawnAtPosition("MobMouse", map.GridCoords);
            entities.AddComponent<CovenMemberComponent>(corpse);
            mobState.ChangeMobState(corpse, MobState.Dead);
            var ally = new CovenRaiseZombieActionEvent { Target = corpse };
            actions.PerformAction((caster, null), (action, actionComp), ally);
            Assert.That(ally.Handled, Is.False);
            Assert.That(actionComp.Cooldown, Is.Null);

            var dead = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            mobState.ChangeMobState(dead, MobState.Dead);
            var cast = new CovenRaiseZombieActionEvent { Target = dead };
            actions.PerformAction((caster, null), (action, actionComp), cast);
            Assert.That(cast.Handled, Is.True);
            Assert.That(actionComp.Cooldown!.Value.End - timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(180)));
            var blocked = new RequestPerformActionEvent(entities.GetNetEntity(action), entities.GetNetEntity(corpse));
            Assert.That(actions.TryPerformAction(caster, blocked), Is.False);

            var query = entities.EntityQueryEnumerator<ZombieComponent, CovenZombieComponent>();
            Assert.That(query.MoveNext(out var zombie, out var zombieComp, out _), Is.True);
            Assert.That(mobState.IsAlive(zombie), Is.True);
            Assert.That(entities.HasComponent<NonSpreaderZombieComponent>(zombie), Is.False);
            zombieComp.BaseZombieInfectionChance = 1f;
            zombieComp.MinZombieInfectionChance = 1f;

            var livingAlly = entities.SpawnAtPosition("MobMouse", map.GridCoords);
            entities.AddComponent<CovenMemberComponent>(livingAlly);
            var hitAlly = new MeleeHitEvent([livingAlly, corpse], zombie, zombie, new DamageSpecifier(), null, map.GridCoords);
            entities.EventBus.RaiseLocalEvent(zombie, hitAlly);
            Assert.That(entities.HasComponent<PendingZombieComponent>(livingAlly), Is.False);
            Assert.That(entities.HasComponent<CovenZombieComponent>(corpse), Is.False);

            var hitVictim = new MeleeHitEvent([living], zombie, zombie, new DamageSpecifier(), null, map.GridCoords);
            entities.EventBus.RaiseLocalEvent(zombie, hitVictim);
            Assert.That(entities.HasComponent<PendingZombieComponent>(living), Is.True);
            Assert.That(entities.HasComponent<CovenZombieComponent>(living), Is.True);
            mobState.ChangeMobState(living, MobState.Dead);

            var zombies = entities.EntityQueryEnumerator<ZombieComponent, CovenZombieComponent>();
            var count = 0;
            EntityUid? secondary = null;
            while (zombies.MoveNext(out var candidate, out _, out _))
            {
                count++;
                if (candidate != zombie)
                    secondary = candidate;
            }
            Assert.That(count, Is.EqualTo(2));
            Assert.That(secondary, Is.Not.Null);
            Assert.That(entities.HasComponent<NonSpreaderZombieComponent>(secondary!.Value), Is.False);
            var secondaryHit = new MeleeHitEvent([livingAlly, corpse], secondary!.Value, secondary.Value, new DamageSpecifier(), null, map.GridCoords);
            entities.EventBus.RaiseLocalEvent(secondary.Value, secondaryHit);
            Assert.That(entities.HasComponent<PendingZombieComponent>(livingAlly), Is.False);
            Assert.That(entities.HasComponent<CovenZombieComponent>(corpse), Is.False);

            var ordinaryCorpse = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            mobState.ChangeMobState(ordinaryCorpse, MobState.Dead);
            var ordinary = server.System<ZombieSystem>().ZombifyEntity(ordinaryCorpse);
            Assert.That(ordinary, Is.Not.Null);
            var ordinaryComp = entities.GetComponent<ZombieComponent>(ordinary!.Value);
            ordinaryComp.BaseZombieInfectionChance = 1f;
            ordinaryComp.MinZombieInfectionChance = 1f;
            var ordinaryHit = new MeleeHitEvent([livingAlly], ordinary.Value, ordinary.Value, new DamageSpecifier(), null, map.GridCoords);
            entities.EventBus.RaiseLocalEvent(ordinary.Value, ordinaryHit);
            Assert.That(entities.HasComponent<PendingZombieComponent>(livingAlly), Is.True);

            var rule = entities.SpawnAtPosition("Coven", map.GridCoords);
            Assert.That(entities.HasComponent<CovenRuleComponent>(rule), Is.True);
            var selection = entities.GetComponent<AntagSelectionComponent>(rule);
            var definition = selection.Definitions.Single(def => def.PrefRoles.Any(role => role.Id == "covenNecromancer"));
            Assert.That(definition.MindRoles!.Any(role => role.Id == "MindRoleCovenNecromancer"), Is.True);
            var selected = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponents(selected, definition.Components);
            Assert.That(entities.HasComponent<CovenMemberComponent>(selected), Is.True);
            Assert.That(entities.GetComponent<CovenNecromancerComponent>(selected).RaiseZombieAction, Is.Not.Null);
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InfectionMarkerIsRemovedWhenCured()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var victim = entities.SpawnAtPosition("MobMouse", map.GridCoords);
            entities.AddComponent<PendingZombieComponent>(victim);
            entities.AddComponent<CovenZombieComponent>(victim);
            entities.RemoveComponent<PendingZombieComponent>(victim);
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var query = entities.EntityQueryEnumerator<CovenZombieComponent>();
            Assert.That(query.MoveNext(out _, out _), Is.False);
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
