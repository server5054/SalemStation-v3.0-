using System.Linq;
using Content.Server.Administration.Managers;
using Content.Server.Antag.Components;
using Content.Server.CovenInGameRules;
using Content.Server.CovenRadio;
using Content.Server.CovenRule;
using Content.Server.GameTicking;
using Content.Shared.Actions.Components;
using Content.Shared.CovenHexMaster;
using Content.Shared.CovenEmpowerment;
using Content.Shared.CovenIllusion;
using Content.Shared.CovenLeader;
using Content.Shared.CovenMember;
using Content.Shared.CovenNecromancy;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio.Components;
using Content.Shared.Roles.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._salemstation;

[TestFixture]
public sealed class CovenAdminTest
{
    [Test]
    public async Task AdminVerbsAssignEachCovenRole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        var admin = server.ResolveDependency<IAdminManager>();
        await server.WaitPost(() => admin.PromoteHost(session));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            admin.DeAdmin(session);
            var target = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, target);
            var menu = server.System<SharedVerbSystem>().GetLocalVerbs(target, target, typeof(Verb), true);
            Assert.That(menu.Any(v => v.Text.StartsWith("Make Coven")), Is.False);
            admin.ReAdmin(session);
        });

        await server.WaitAssertion(() =>
        {
            var verbs = server.System<SharedVerbSystem>();
            var ticker = server.System<GameTicker>();
            var cases = new (string Name, string Role, Type Component, string Action)[]
            {
                ("Make Coven Leader", "covenLeader", typeof(CovenLeaderComponent), "ActionAntagMindSwap"),
                ("Make Coven Hex Master", "covenHexMaster", typeof(CovenHexMasterComponent), "ActionTriggerHex"),
                ("Make Coven Necromancer", "covenNecromancer", typeof(CovenNecromancerComponent), "ActionCovenRaiseZombie"),
                ("Make Coven Illusionist", "covenIllusionist", typeof(CovenIllusionistComponent), "ActionCovenGlamour"),
            };
            EntityUid? ruleUid = null;
            EntityUid lastTarget = default;
            foreach (var (name, role, component, action) in cases)
            {
                var target = entities.SpawnAtPosition("MobHuman", map.GridCoords);
                lastTarget = target;
                server.PlayerMan.SetAttachedEntity(session, target);
                var menu = verbs.GetLocalVerbs(target, target, typeof(Verb), true);
                var verb = menu.Single(v => v.Text == name);
                Assert.That(verb.Category, Is.EqualTo(VerbCategory.Antag));
                Assert.That(verb.Disabled, Is.False);
                verbs.ExecuteVerb(verb, target, target, true);
                Assert.That(entities.HasComponent<CovenMemberComponent>(target), Is.True);
                Assert.That(entities.HasComponent(target, component), Is.True);
                Assert.That(entities.GetComponent<ActiveRadioComponent>(target).Channels, Does.Contain(CovenRadioSystem.Channel));
                Assert.That(entities.GetComponent<ActionsComponent>(target).Actions.Any(a =>
                    entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == action), Is.True);
                var mind = entities.GetComponent<MindContainerComponent>(target).Mind!.Value;
                var roles = entities.GetComponent<MindComponent>(mind).MindRoleContainer.ContainedEntities;
                Assert.That(roles.Any(r => entities.TryGetComponent<MindRoleComponent>(r, out var mindRole) &&
                                           mindRole.AntagPrototype?.Id == role), Is.True);
                var query = entities.EntityQueryEnumerator<CovenRuleComponent, AntagSelectionComponent>();
                var activeRules = 0;
                while (query.MoveNext(out var foundRule, out var rule, out var selection))
                {
                    if (!ticker.IsGameRuleActive(foundRule))
                        continue;
                    activeRules++;
                    ruleUid ??= foundRule;
                    Assert.That(foundRule, Is.EqualTo(ruleUid));
                    Assert.That(rule.EnableVictory, Is.False);
                    Assert.That(rule.ActiveAntags, Does.Contain(target));
                    Assert.That(selection.AssignmentComplete, Is.True);
                }
                Assert.That(activeRules, Is.EqualTo(1));
                Assert.That(verbs.GetLocalVerbs(target, target, typeof(Verb), true).Single(v => v.Text == name).Disabled, Is.True);
            }
            server.System<MobStateSystem>().ChangeMobState(lastTarget, MobState.Dead);
            Assert.That(entities.GetComponent<CovenRuleComponent>(ruleUid!.Value).WeWon, Is.False);
            Assert.That(ticker.IsGameRuleActive(ruleUid.Value), Is.True);
            Assert.That(ticker.EndGameRule(ruleUid!.Value), Is.True);
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AdminAssignmentReusesActiveCovenRule()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            Assert.That(ticker.StartGameRule("Coven", out var ruleUid), Is.True);
            var target = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, target);
            Assert.That(server.System<CovenRuleSystem>().MakeAdminCoven(session, target, "covenNecromancer"), Is.True);
            var rule = entities.GetComponent<CovenRuleComponent>(ruleUid);
            Assert.That(rule.EnableVictory, Is.True);
            Assert.That(rule.ActiveAntags, Does.Contain(target));
            Assert.That(entities.GetComponent<CovenNecromancerComponent>(target).RaiseZombieAction, Is.Not.Null);
            Assert.That(server.System<CovenRuleSystem>().MakeAdminCoven(session, target, "covenLeader"), Is.False);
            Assert.That(entities.HasComponent<CovenLeaderComponent>(target), Is.False);
            Assert.That(ticker.EndGameRule(ruleUid), Is.True);
        });
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CovenRoundAdoptsExistingAdminCoven()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            var target = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, target);
            Assert.That(server.System<CovenRuleSystem>().MakeAdminCoven(session, target, "covenLeader"), Is.True);
            var query = entities.EntityQueryEnumerator<CovenRuleComponent, AntagSelectionComponent>();
            EntityUid adminUid = default;
            CovenRuleComponent? adminRule = null;
            while (query.MoveNext(out var uid, out var candidate, out _))
            {
                if (!ticker.IsGameRuleActive(uid))
                    continue;
                adminUid = uid;
                adminRule = candidate;
                break;
            }
            Assert.That(adminRule, Is.Not.Null);
            var empowerment = entities.AddComponent<CovenEmpoweredComponent>(target);
            var action = empowerment.SmiteAction;
            adminRule!.Empowered = target;
            adminRule.EmpowermentAt = TimeSpan.Zero;

            Assert.That(ticker.StartGameRule("Coven", out var roundUid), Is.True);
            var roundRule = entities.GetComponent<CovenRuleComponent>(roundUid);
            Assert.That(ticker.IsGameRuleActive(adminUid), Is.False);
            Assert.That(roundRule.ActiveAntags, Does.Contain(target));
            Assert.That(roundRule.Empowered, Is.EqualTo(target));
            Assert.That(roundRule.EmpowermentAt, Is.EqualTo(TimeSpan.Zero));
            Assert.That(entities.GetComponent<CovenEmpoweredComponent>(target).SmiteAction, Is.EqualTo(action));
            Assert.That(entities.GetComponent<AntagSelectionComponent>(roundUid).AssignedSessions, Does.Contain(session));
            ticker.EndGameRule(roundUid);
        });
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
