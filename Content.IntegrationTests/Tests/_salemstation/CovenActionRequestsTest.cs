using System.Linq;
using System.Numerics;
using Content.Server.CovenInGameRules;
using Content.Server.CovenLeaderMindSwap;
using Content.Server.MindSwapTracker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CovenHexed;
using Content.Shared.CovenHexMaster;
using Content.Shared.CovenLeader;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mindshield.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._salemstation;

[TestFixture]
public sealed class CovenActionRequestsTest
{
    [Test]
    public async Task MindlessTargetAndMovedMindAreHandledSafely()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid trackedTarget = default;
        await server.WaitAssertion(() =>
        {
            var minds = server.System<SharedMindSystem>();
            var actions = server.System<SharedActionsSystem>();
            var swaps = server.System<CovenLeaderMindSwapSystem>();
            var leader = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<CovenLeaderComponent>(leader);
            var leaderMind = minds.CreateMind(null);
            minds.TransferTo(leaderMind, leader, mind: leaderMind);
            var mouse = entities.SpawnAtPosition("MobMouse", map.GridCoords);
            var action = entities.GetComponent<ActionsComponent>(leader).Actions.Single(a =>
                entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "ActionAntagMindSwap");
            Assert.That(actions.TryPerformAction(leader, new RequestPerformActionEvent(
                entities.GetNetEntity(action), entities.GetNetEntity(mouse))), Is.True);
            Assert.That(entities.GetComponent<MindContainerComponent>(mouse).Mind, Is.EqualTo(leaderMind.Owner));
            swaps.Update(30f);
            Assert.That(entities.GetComponent<MindContainerComponent>(leader).Mind, Is.EqualTo(leaderMind.Owner));
            Assert.That(entities.GetComponent<MindContainerComponent>(mouse).Mind, Is.Null);

            var otherLeader = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var target = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            trackedTarget = target;
            var elsewhere = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<CovenLeaderComponent>(otherLeader);
            var firstMind = minds.CreateMind(null);
            var secondMind = minds.CreateMind(null);
            minds.TransferTo(firstMind, otherLeader, mind: firstMind);
            minds.TransferTo(secondMind, target, mind: secondMind);
            var otherAction = entities.GetComponent<ActionsComponent>(otherLeader).Actions.Single(a =>
                entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "ActionAntagMindSwap");
            Assert.That(actions.TryPerformAction(otherLeader, new RequestPerformActionEvent(
                entities.GetNetEntity(otherAction), entities.GetNetEntity(target))), Is.True);
            minds.TransferTo(secondMind, elsewhere, mind: secondMind);
            swaps.Update(30f);
            Assert.That(entities.GetComponent<MindContainerComponent>(target).Mind, Is.EqualTo(firstMind.Owner));
            Assert.That(entities.GetComponent<MindContainerComponent>(elsewhere).Mind, Is.EqualTo(secondMind.Owner));
            Assert.That(entities.GetComponent<MindContainerComponent>(otherLeader).Mind, Is.Null);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(entities.HasComponent<MindSwapTrackerComponent>(trackedTarget), Is.False));
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AdminLeaderSwapsAndRestoresMinds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        NetEntity actionNet = default;
        await server.WaitAssertion(() =>
        {
            var leader = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var target = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, leader);
            Assert.That(server.System<CovenRuleSystem>().MakeAdminCoven(session, leader, "covenLeader"), Is.True);
            var minds = server.System<SharedMindSystem>();
            var targetMind = minds.CreateMind(null);
            minds.TransferTo(targetMind, target, mind: targetMind);
            var leaderMind = entities.GetComponent<MindContainerComponent>(leader).Mind!.Value;
            var action = entities.GetComponent<ActionsComponent>(leader).Actions.Single(a =>
                entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "ActionAntagMindSwap");
            actionNet = entities.GetNetEntity(action);
            Assert.That(entities.GetComponent<ActionComponent>(action).Icon, Is.Not.Null);
            var actions = server.System<SharedActionsSystem>();
            var request = new RequestPerformActionEvent(entities.GetNetEntity(action), entities.GetNetEntity(target));

            entities.AddComponent<MindShieldComponent>(target);
            actions.TryPerformAction(leader, request);
            Assert.That(entities.GetComponent<MindContainerComponent>(leader).Mind, Is.EqualTo(leaderMind));
            entities.RemoveComponent<MindShieldComponent>(target);

            Assert.That(actions.TryPerformAction(leader, request), Is.True);
            Assert.That(entities.GetComponent<MindContainerComponent>(target).Mind, Is.EqualTo(leaderMind));
            Assert.That(entities.GetComponent<MindContainerComponent>(leader).Mind, Is.EqualTo(targetMind.Owner));
            Assert.That(session.AttachedEntity, Is.EqualTo(target));
            server.System<CovenLeaderMindSwapSystem>().Update(29f);
            Assert.That(session.AttachedEntity, Is.EqualTo(target));
            server.System<CovenLeaderMindSwapSystem>().Update(1f);
            Assert.That(entities.GetComponent<MindContainerComponent>(leader).Mind, Is.EqualTo(leaderMind));
            Assert.That(entities.GetComponent<MindContainerComponent>(target).Mind, Is.EqualTo(targetMind.Owner));
            Assert.That(session.AttachedEntity, Is.EqualTo(leader));
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var clientAction = pair.Client.EntMan.GetEntity(actionNet);
            Assert.That(pair.Client.EntMan.GetComponent<ActionComponent>(clientAction).Icon, Is.Not.Null);
            Assert.That(pair.Client.EntMan.HasComponent<EntityTargetActionComponent>(clientAction), Is.True);
        });
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AdminHexMasterActionsAcceptValidatedRequests()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        NetEntity hexNet = default;
        NetEntity igniteNet = default;
        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var target = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, caster);
            Assert.That(server.System<CovenRuleSystem>().MakeAdminCoven(session, caster, "covenHexMaster"), Is.True);
            var minds = server.System<SharedMindSystem>();
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, target, mind: mind);
            var master = entities.GetComponent<CovenHexMasterComponent>(caster);
            var hex = master.ActionHexPlayerEntity!.Value;
            var ignite = master.ActionTriggerHexEntity!.Value;
            hexNet = entities.GetNetEntity(hex);
            igniteNet = entities.GetNetEntity(ignite);
            Assert.That(entities.GetComponent<ActionComponent>(hex).Icon, Is.Not.Null);
            Assert.That(entities.GetComponent<ActionComponent>(ignite).Icon, Is.Not.Null);
            var actions = server.System<SharedActionsSystem>();
            Assert.That(actions.TryPerformAction(caster, new RequestPerformActionEvent(
                entities.GetNetEntity(hex), entities.GetNetEntity(target))), Is.True);
            Assert.That(entities.HasComponent<CovenHexedComponent>(target), Is.True);
            var distant = entities.SpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(30, 0)));
            var distantMind = minds.CreateMind(null);
            minds.TransferTo(distantMind, distant, mind: distantMind);
            Assert.That(actions.TryPerformAction(caster, new RequestPerformActionEvent(
                entities.GetNetEntity(hex), entities.GetNetEntity(distant))), Is.False);
            Assert.That(entities.HasComponent<CovenHexedComponent>(distant), Is.False);
            Assert.That(actions.TryPerformAction(caster, new RequestPerformActionEvent(entities.GetNetEntity(ignite))), Is.True);
            Assert.That(entities.GetComponent<CovenHexedComponent>(target).TimerStarted, Is.True);
            Assert.That(entities.HasComponent<CovenHexChannelingComponent>(caster), Is.True);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var clientHex = pair.Client.EntMan.GetEntity(hexNet);
            var clientIgnite = pair.Client.EntMan.GetEntity(igniteNet);
            Assert.That(pair.Client.EntMan.GetComponent<ActionComponent>(clientHex).Icon, Is.Not.Null);
            Assert.That(pair.Client.EntMan.HasComponent<EntityTargetActionComponent>(clientHex), Is.True);
            Assert.That(pair.Client.EntMan.GetComponent<ActionComponent>(clientIgnite).Icon, Is.Not.Null);
            Assert.That(pair.Client.EntMan.HasComponent<InstantActionComponent>(clientIgnite), Is.True);
        });
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
