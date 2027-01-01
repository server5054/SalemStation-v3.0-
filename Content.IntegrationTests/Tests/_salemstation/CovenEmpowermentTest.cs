using Content.Server.CovenNecromancy;
using Content.Server.CovenInGameRules;
using Content.Server.CovenHexAbilitySystem;
using Content.Server.CovenRule;
using Content.Server.GameTicking;
using Content.Server.Zombies;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CovenEmpowerment;
using Content.Shared.CovenHexed;
using Content.Shared.CovenHexMaster;
using Content.Shared.CovenIllusion;
using Content.Shared.CovenLeader;
using Content.Shared.CovenMember;
using Content.Shared.CovenNecromancy;
using Content.Shared.Damage.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._salemstation;

[TestFixture]
public sealed class CovenEmpowermentTest
{
    [Test]
    public async Task EmpoweredHexCausesCollateralExplosion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var normalMap = await pair.CreateTestMap();
        var empoweredMap = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid normalBystander = default;
        EntityUid empoweredBystander = default;
        await server.WaitAssertion(() =>
        {
            var normalCaster = entities.SpawnAtPosition("MobHuman", normalMap.GridCoords);
            var empoweredCaster = entities.SpawnAtPosition("MobHuman", empoweredMap.GridCoords);
            entities.AddComponent<CovenHexMasterComponent>(normalCaster);
            entities.AddComponent<CovenHexMasterComponent>(empoweredCaster);
            entities.AddComponent<CovenEmpoweredComponent>(empoweredCaster);
            var normalVictim = entities.SpawnAtPosition("MobHuman", normalMap.GridCoords);
            var empoweredVictim = entities.SpawnAtPosition("MobHuman", empoweredMap.GridCoords);
            normalBystander = entities.SpawnAtPosition("MobHuman", normalMap.GridCoords);
            empoweredBystander = entities.SpawnAtPosition("MobHuman", empoweredMap.GridCoords);
            var normalMark = entities.AddComponent<CovenHexedComponent>(normalVictim);
            normalMark.Caster = normalCaster;
            normalMark.TimerStarted = true;
            normalMark.DetonationTime = timing.CurTime;
            var empoweredMark = entities.AddComponent<CovenHexedComponent>(empoweredVictim);
            empoweredMark.Caster = empoweredCaster;
            empoweredMark.TimerStarted = true;
            empoweredMark.DetonationTime = timing.CurTime;
            server.System<CovenHexAbilitySystem>().Update(0);
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            var normalDamage = entities.GetComponent<DamageableComponent>(normalBystander).Damage.DamageDict["Blunt"].Float();
            var empoweredDamage = entities.GetComponent<DamageableComponent>(empoweredBystander).Damage.DamageDict["Blunt"].Float();
            Assert.That(empoweredDamage, Is.GreaterThan(normalDamage + 20f));
        });
        await server.WaitPost(() =>
        {
            entities.DeleteEntity(normalMap.MapUid);
            entities.DeleteEntity(empoweredMap.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ScheduleStartsTenMinutesAfterRoundStart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        await server.WaitAssertion(() =>
        {
            ticker.StartRound();
            ticker.StartGameRule("Coven", out var ruleUid);
            var rule = server.EntMan.GetComponent<CovenRuleComponent>(ruleUid);
            server.System<CovenRuleSystem>().Update(0);
            Assert.That(rule.EmpowermentAt, Is.EqualTo(ticker.RoundStartTimeSpan + TimeSpan.FromMinutes(10)));
            Assert.That(rule.Empowered, Is.Null);
            ticker.EndGameRule(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BroadcastWindowOpensWithoutStartingCooldown()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        NetEntity actionNet = default;

        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, caster);
            entities.AddComponent<CovenIllusionistComponent>(caster);
            var empowered = entities.AddComponent<CovenEmpoweredComponent>(caster);
            var action = empowered.BroadcastAction!.Value;
            actionNet = entities.GetNetEntity(action);
            var comp = entities.GetComponent<ActionComponent>(action);
            server.System<SharedActionsSystem>().PerformAction((caster, null), (action, comp), new CovenBroadcastEvent());
            Assert.That(comp.Cooldown, Is.Null);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var action = client.EntMan.GetEntity(actionNet);
            Assert.That(client.System<SharedUserInterfaceSystem>().IsUiOpen(action, CovenBroadcastUiKey.Key), Is.True);
        });
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SelectionAndDeathTransfer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var ticker = server.System<GameTicker>();
        var system = server.System<CovenRuleSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var mobState = server.System<MobStateSystem>();
        var minds = server.System<SharedMindSystem>();

        await server.WaitAssertion(() =>
        {
            ticker.StartGameRule("Coven", out var ruleUid);
            var rule = entities.GetComponent<CovenRuleComponent>(ruleUid);
            var first = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var second = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<CovenMemberComponent>(first);
            entities.AddComponent<CovenMemberComponent>(second);
            var survivor = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var survivorMind = minds.CreateMind(null);
            minds.TransferTo(survivorMind, survivor, mind: survivorMind);

            rule.EmpowermentAt = timing.CurTime + TimeSpan.FromTicks(1);
            system.Update(0);
            Assert.That(rule.Empowered, Is.Null);
            rule.EmpowermentAt = timing.CurTime;
            system.Update(0);
            var selected = rule.Empowered!.Value;
            Assert.That(selected == first || selected == second, Is.True);
            var other = selected == first ? second : first;
            Assert.That(entities.HasComponent<CovenEmpoweredComponent>(selected), Is.True);
            Assert.That(entities.HasComponent<CovenEmpoweredComponent>(other), Is.False);
            mobState.ChangeMobState(selected, MobState.Dead);
            system.Update(0);
            Assert.That(rule.Empowered, Is.EqualTo(other));
            Assert.That(entities.HasComponent<CovenEmpoweredComponent>(selected), Is.False);
            Assert.That(entities.HasComponent<CovenEmpoweredComponent>(other), Is.True);
            mobState.ChangeMobState(other, MobState.Dead);
            system.Update(0);
            Assert.That(rule.Empowered, Is.Null);
            Assert.That(entities.HasComponent<CovenEmpoweredComponent>(other), Is.False);
            ticker.EndGameRule(ruleUid);
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SmiteAndBroadcastActions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var actions = server.System<SharedActionsSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        await server.WaitAssertion(() =>
        {
            var leader = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<CovenLeaderComponent>(leader);
            var empowered = entities.AddComponent<CovenEmpoweredComponent>(leader);
            var smite = empowered.SmiteAction!.Value;
            var smiteAction = entities.GetComponent<ActionComponent>(smite);
            Assert.That(smiteAction.UseDelay, Is.EqualTo(TimeSpan.FromMinutes(1)));
            var victim = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var strike = new CovenSmiteEvent { Target = victim };
            actions.PerformAction((leader, null), (smite, smiteAction), strike);
            Assert.That(strike.Handled, Is.True);
            Assert.That(entities.GetComponent<DamageableComponent>(victim).Damage.DamageDict["Slash"].Float(), Is.GreaterThanOrEqualTo(600f));
            Assert.That(server.System<MobStateSystem>().IsDead(victim), Is.True);
            Assert.That(smiteAction.Cooldown!.Value.End - timing.CurTime, Is.EqualTo(TimeSpan.FromMinutes(1)));
            entities.RemoveComponent<CovenEmpoweredComponent>(leader);
            Assert.That(entities.Deleted(smite) || entities.IsQueuedForDeletion(smite), Is.True);

            var illusionist = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<CovenIllusionistComponent>(illusionist);
            var power = entities.AddComponent<CovenEmpoweredComponent>(illusionist);
            var broadcast = power.BroadcastAction!.Value;
            var broadcastAction = entities.GetComponent<ActionComponent>(broadcast);
            Assert.That(broadcastAction.UseDelay, Is.EqualTo(TimeSpan.FromMinutes(1)));
            var stranger = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.EventBus.RaiseLocalEvent(broadcast, new CovenBroadcastMessage("Sender", "Forged") { Actor = stranger });
            entities.EventBus.RaiseLocalEvent(broadcast, new CovenBroadcastMessage("", "Empty sender") { Actor = illusionist });
            entities.EventBus.RaiseLocalEvent(broadcast, new CovenBroadcastMessage("Sender", new string('x', 501)) { Actor = illusionist });
            Assert.That(broadcastAction.Cooldown, Is.Null);
            entities.EventBus.RaiseLocalEvent(broadcast, new CovenBroadcastMessage("Sender", "Test message") { Actor = illusionist });
            Assert.That(broadcastAction.Cooldown!.Value.End - timing.CurTime, Is.EqualTo(TimeSpan.FromMinutes(1)));
            var end = broadcastAction.Cooldown.Value.End;
            entities.EventBus.RaiseLocalEvent(broadcast, new CovenBroadcastMessage("Sender", "Second message") { Actor = illusionist });
            Assert.That(broadcastAction.Cooldown!.Value.End, Is.EqualTo(end));
            entities.RemoveComponent<CovenEmpoweredComponent>(illusionist);
            Assert.That(entities.Deleted(broadcast) || entities.IsQueuedForDeletion(broadcast), Is.True);
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ZombieSpeedTracksNecromancerEmpowerment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var mobState = server.System<MobStateSystem>();
        var zombies = server.System<ZombieSystem>();

        await server.WaitAssertion(() =>
        {
            var necromancer = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<CovenNecromancerComponent>(necromancer);
            var corpse = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            mobState.ChangeMobState(corpse, MobState.Dead);
            var zombie = zombies.ZombifyEntity(corpse, covenZombie: true)!.Value;
            var speed = entities.GetComponent<MovementSpeedModifierComponent>(zombie);
            var walk = speed.CurrentWalkSpeed;
            var sprint = speed.CurrentSprintSpeed;

            entities.AddComponent<CovenEmpoweredComponent>(necromancer);
            Assert.That(speed.CurrentWalkSpeed, Is.EqualTo(walk * 1.25f).Within(0.001f));
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(sprint * 1.25f).Within(0.001f));

            var secondCorpse = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            mobState.ChangeMobState(secondCorpse, MobState.Dead);
            var second = zombies.ZombifyEntity(secondCorpse, covenZombie: true)!.Value;
            Assert.That(entities.HasComponent<CovenEmpoweredZombieComponent>(second), Is.True);
            entities.RemoveComponent<CovenEmpoweredComponent>(necromancer);
            Assert.That(speed.CurrentWalkSpeed, Is.EqualTo(walk).Within(0.001f));
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(sprint).Within(0.001f));
            Assert.That(entities.HasComponent<CovenEmpoweredZombieComponent>(second), Is.False);
            entities.AddComponent<CovenEmpoweredComponent>(necromancer);
            entities.RemoveComponent<CovenZombieComponent>(zombie);
            Assert.That(entities.HasComponent<CovenEmpoweredZombieComponent>(zombie), Is.False);
            Assert.That(speed.CurrentWalkSpeed, Is.EqualTo(walk).Within(0.001f));
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
