using Content.Server.CovenHexAbilitySystem;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration;
using Content.Shared.CovenHexAbilityEvents;
using Content.Shared.CovenHexed;
using Content.Shared.CovenHexMaster;
using Content.Shared.Damage.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._salemstation;

[TestFixture]
public sealed class CovenHexTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: CovenHexTestVictim
  components:
  - type: Damageable
  - type: MobState
  - type: MindContainer
";

    [Test]
    public async Task HexCountdownAndDamage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var mindSystem = server.System<SharedMindSystem>();
        var hexSystem = server.System<CovenHexAbilitySystem>();
        var blocker = server.System<ActionBlockerSystem>();

        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var victim = entities.SpawnAtPosition("CovenHexTestVictim", map.GridCoords);
            var invalid = entities.SpawnAtPosition(null, map.GridCoords);
            var master = entities.AddComponent<CovenHexMasterComponent>(caster);
            var mind = mindSystem.CreateMind(null);
            mindSystem.TransferTo(mind, victim, mind: mind);

            var emptyIgnite = new CovenTriggerHexActionEvent { Performer = caster };
            entities.EventBus.RaiseEvent(EventSource.Local, emptyIgnite);
            Assert.That(emptyIgnite.Handled, Is.False);
            Assert.That(master.HexFlameEntity, Is.Null);
            Assert.That(blocker.CanMove(caster), Is.True);

            var invalidHex = new CovenHexPlayerActionEvent { Performer = caster, Target = invalid };
            entities.EventBus.RaiseEvent(EventSource.Local, invalidHex);
            Assert.That(invalidHex.Handled, Is.False);
            Assert.That(entities.HasComponent<CovenHexedComponent>(invalid), Is.False);

            var hex = new CovenHexPlayerActionEvent { Performer = caster, Target = victim };
            entities.EventBus.RaiseEvent(EventSource.Local, hex);
            Assert.That(hex.Handled, Is.True);
            var mark = entities.GetComponent<CovenHexedComponent>(victim);
            Assert.That(mark.TimerStarted, Is.False);

            var ignite = new CovenTriggerHexActionEvent { Performer = caster };
            entities.EventBus.RaiseEvent(EventSource.Local, ignite);
            Assert.That(ignite.Handled, Is.True);
            Assert.That(mark.DetonationTime - timing.CurTime, Is.EqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(mark.Caster, Is.EqualTo(caster));
            Assert.That(blocker.CanMove(caster), Is.False);
            Assert.That(master.HexFlameEntity, Is.Not.Null);
            Assert.That(entities.GetComponent<TimedDespawnComponent>(master.HexFlameEntity!.Value).Lifetime, Is.EqualTo(300f));

            var repeat = new CovenTriggerHexActionEvent { Performer = caster };
            entities.EventBus.RaiseEvent(EventSource.Local, repeat);
            Assert.That(repeat.Handled, Is.False);
            hexSystem.Update(0f);
            Assert.That(entities.GetComponent<DamageableComponent>(victim).TotalDamage.Float(), Is.EqualTo(0f));

            mark.DetonationTime = timing.CurTime;
            entities.GetComponent<CovenHexChannelingComponent>(caster).EndTime = timing.CurTime;
            hexSystem.Update(0f);
            Assert.That(entities.GetComponent<DamageableComponent>(victim).TotalDamage.Float(), Is.EqualTo(100f));
            Assert.That(blocker.CanMove(caster), Is.True);
            Assert.That(entities.HasComponent<CovenHexChannelingComponent>(caster), Is.False);

            var children = entities.GetComponent<TransformComponent>(victim).ChildEnumerator;
            Assert.That(children.MoveNext(out var flame), Is.True);
            Assert.That(entities.GetComponent<TimedDespawnComponent>(flame).Lifetime, Is.EqualTo(5f));
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeathCancelsOnlyOwnersCountdown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var mindSystem = server.System<SharedMindSystem>();
        var mobState = server.System<MobStateSystem>();
        var hexSystem = server.System<CovenHexAbilitySystem>();
        var blocker = server.System<ActionBlockerSystem>();
        EntityUid flame = default;

        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var otherCaster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var master = entities.AddComponent<CovenHexMasterComponent>(caster);
            entities.AddComponent<CovenHexMasterComponent>(otherCaster);
            var first = entities.SpawnAtPosition("CovenHexTestVictim", map.GridCoords);
            var second = entities.SpawnAtPosition("CovenHexTestVictim", map.GridCoords);
            var third = entities.SpawnAtPosition("CovenHexTestVictim", map.GridCoords);
            var firstMind = mindSystem.CreateMind(null);
            var secondMind = mindSystem.CreateMind(null);
            var thirdMind = mindSystem.CreateMind(null);
            mindSystem.TransferTo(firstMind, first, mind: firstMind);
            mindSystem.TransferTo(secondMind, second, mind: secondMind);
            mindSystem.TransferTo(thirdMind, third, mind: thirdMind);

            var hex = new CovenHexPlayerActionEvent { Performer = caster, Target = first };
            entities.EventBus.RaiseEvent(EventSource.Local, hex);
            var ignite = new CovenTriggerHexActionEvent { Performer = caster };
            entities.EventBus.RaiseEvent(EventSource.Local, ignite);
            Assert.That(ignite.Handled, Is.True);
            Assert.That(blocker.CanMove(caster), Is.False);

            var otherHex = new CovenHexPlayerActionEvent { Performer = otherCaster, Target = second };
            entities.EventBus.RaiseEvent(EventSource.Local, otherHex);
            var otherIgnite = new CovenTriggerHexActionEvent { Performer = otherCaster };
            entities.EventBus.RaiseEvent(EventSource.Local, otherIgnite);
            Assert.That(otherIgnite.Handled, Is.True);
            var moreHex = new CovenHexPlayerActionEvent { Performer = caster, Target = third };
            entities.EventBus.RaiseEvent(EventSource.Local, moreHex);
            var moreIgnite = new CovenTriggerHexActionEvent { Performer = caster };
            entities.EventBus.RaiseEvent(EventSource.Local, moreIgnite);
            Assert.That(moreIgnite.Handled, Is.True);
            Assert.That(blocker.CanMove(caster), Is.False);
            var mark = entities.GetComponent<CovenHexedComponent>(first);
            var otherMark = entities.GetComponent<CovenHexedComponent>(second);
            var thirdMark = entities.GetComponent<CovenHexedComponent>(third);
            flame = master.HexFlameEntity!.Value;

            mobState.ChangeMobState(caster, MobState.Dead);
            Assert.That(mark.TimerStarted, Is.False);
            Assert.That(mark.Caster, Is.Null);
            Assert.That(thirdMark.TimerStarted, Is.False);
            Assert.That(thirdMark.Caster, Is.Null);
            Assert.That(otherMark.TimerStarted, Is.True);
            Assert.That(otherMark.Caster, Is.EqualTo(otherCaster));
            Assert.That(master.HexFlameEntity, Is.Null);
            Assert.That(entities.HasComponent<CovenHexChannelingComponent>(caster), Is.False);
            Assert.That(entities.HasComponent<CovenHexChannelingComponent>(otherCaster), Is.True);

            mark.DetonationTime = timing.CurTime;
            otherMark.DetonationTime = timing.CurTime;
            entities.GetComponent<CovenHexChannelingComponent>(otherCaster).EndTime = timing.CurTime;
            hexSystem.Update(0f);
            Assert.That(entities.GetComponent<DamageableComponent>(first).TotalDamage.Float(), Is.Zero);
            Assert.That(entities.GetComponent<DamageableComponent>(third).TotalDamage.Float(), Is.Zero);
            Assert.That(entities.GetComponent<DamageableComponent>(second).TotalDamage.Float(), Is.EqualTo(100f));
            Assert.That(blocker.CanMove(otherCaster), Is.True);

            var deadIgnite = new CovenTriggerHexActionEvent { Performer = caster };
            entities.EventBus.RaiseEvent(EventSource.Local, deadIgnite);
            Assert.That(deadIgnite.Handled, Is.False);
            mobState.ChangeMobState(caster, MobState.Alive);
            Assert.That(blocker.CanMove(caster), Is.True);
            var reIgnite = new CovenTriggerHexActionEvent { Performer = caster };
            entities.EventBus.RaiseEvent(EventSource.Local, reIgnite);
            Assert.That(reIgnite.Handled, Is.True);
            Assert.That(blocker.CanMove(caster), Is.False);

            entities.AddComponent<AdminFrozenComponent>(caster);
            entities.RemoveComponent<CovenHexMasterComponent>(caster);
            Assert.That(mark.TimerStarted, Is.False);
            Assert.That(entities.HasComponent<CovenHexChannelingComponent>(caster), Is.False);
            Assert.That(blocker.CanMove(caster), Is.False);
            entities.RemoveComponent<AdminFrozenComponent>(caster);
            Assert.That(blocker.CanMove(caster), Is.True);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() => Assert.That(entities.Deleted(flame), Is.True));
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ImmobilizationReachesClientAndRestoresAfterCompletion()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var hexSystem = server.System<CovenHexAbilitySystem>();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        EntityUid caster = default;
        EntityUid victim = default;
        NetEntity netCaster = default;

        await server.WaitAssertion(() =>
        {
            caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            victim = entities.SpawnAtPosition("CovenHexTestVictim", map.GridCoords);
            netCaster = entities.GetNetEntity(caster);
            server.PlayerMan.SetAttachedEntity(session, caster);
            entities.AddComponent<CovenHexMasterComponent>(caster);
            entities.AddComponent<CovenHexedComponent>(victim);
            var ignite = new CovenTriggerHexActionEvent { Performer = caster };
            entities.EventBus.RaiseEvent(EventSource.Local, ignite);
            Assert.That(ignite.Handled, Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var clientCaster = client.EntMan.GetEntity(netCaster);
            Assert.That(client.EntMan.HasComponent<CovenHexChannelingComponent>(clientCaster), Is.True);
            Assert.That(client.System<ActionBlockerSystem>().CanMove(clientCaster), Is.False);
        });

        await server.WaitAssertion(() =>
        {
            entities.GetComponent<CovenHexedComponent>(victim).DetonationTime = timing.CurTime;
            entities.GetComponent<CovenHexChannelingComponent>(caster).EndTime = timing.CurTime;
            hexSystem.Update(0f);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var clientCaster = client.EntMan.GetEntity(netCaster);
            Assert.That(client.EntMan.HasComponent<CovenHexChannelingComponent>(clientCaster), Is.False);
            Assert.That(client.System<ActionBlockerSystem>().CanMove(clientCaster), Is.True);
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
