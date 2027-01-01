using System.Collections.Generic;
using System.Linq;
using Content.Client.Inventory;
using Content.Server.Antag.Components;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CovenIllusion;
using Content.Shared.CovenMember;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._salemstation;

[TestFixture]
public sealed class CovenIllusionistTest
{
    [Test]
    public async Task GlamoursAreIndependentAndViewerSpecific()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var actions = server.System<SharedActionsSystem>();
        var inventory = server.System<InventorySystem>();

        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var illusionist = entities.AddComponent<CovenIllusionistComponent>(caster);
            var action = illusionist.ApplyAction!.Value;
            var actionComp = entities.GetComponent<ActionComponent>(action);
            Assert.That(actionComp.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(180)));

            var configure = illusionist.ConfigureAction!.Value;
            var invalidConfig = new CovenGlamourSaveMessage(new string('x', 41), new()) { Actor = caster };
            entities.EventBus.RaiseLocalEvent(configure, invalidConfig);
            Assert.That(illusionist.Name, Is.Empty);
            var invalidSlot = new CovenGlamourSaveMessage("Rejected", new() { ["head"] = "ClothingShoesBootsJack" }) { Actor = caster };
            entities.EventBus.RaiseLocalEvent(configure, invalidSlot);
            Assert.That(illusionist.Name, Is.Empty);
            var save = new CovenGlamourSaveMessage("A False Name", new Dictionary<string, EntProtoId> { ["head"] = "ClothingHeadHatBeret" }) { Actor = caster };
            entities.EventBus.RaiseLocalEvent(configure, save);
            Assert.That(illusionist.Name, Is.EqualTo("A False Name"));
            Assert.That(illusionist.Clothing["head"].Id, Is.EqualTo("ClothingHeadHatBeret"));
            var stranger = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<CovenIllusionistComponent>(stranger);
            var forged = new CovenGlamourSaveMessage("Forged", new()) { Actor = stranger };
            entities.EventBus.RaiseLocalEvent(configure, forged);
            Assert.That(illusionist.Name, Is.EqualTo("A False Name"));

            var victim = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<ActorComponent>(victim);
            var realName = Identity.Name(victim, entities, victim);
            inventory.TryGetSlotEntity(victim, "head", out var headBefore);

            var ally = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<ActorComponent>(ally);
            entities.AddComponent<CovenMemberComponent>(ally);
            var invalid = new CovenApplyGlamourEvent { Target = ally };
            actions.PerformAction((caster, null), (action, actionComp), invalid);
            Assert.That(invalid.Handled, Is.False);
            Assert.That(actionComp.Cooldown, Is.Null);

            var cast = new CovenApplyGlamourEvent { Target = victim };
            actions.PerformAction((caster, null), (action, actionComp), cast);
            Assert.That(cast.Handled, Is.True);
            Assert.That(actionComp.Cooldown, Is.Not.Null);
            Assert.That(Identity.Name(victim, entities, caster), Is.EqualTo("A False Name"));
            Assert.That(Identity.Name(victim, entities, victim), Is.EqualTo(realName));
            Assert.That(entities.GetComponent<CovenGlamourComponent>(victim).Clothing["head"].Id, Is.EqualTo("ClothingHeadHatBeret"));
            inventory.TryGetSlotEntity(victim, "head", out var headAfter);
            Assert.That(headAfter, Is.EqualTo(headBefore));

            illusionist.Name = "Another Name";
            var second = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<ActorComponent>(second);
            var anotherCast = new CovenApplyGlamourEvent { Performer = caster, Target = second };
            entities.EventBus.RaiseEvent(EventSource.Local, anotherCast);
            Assert.That(anotherCast.Handled, Is.True);
            Assert.That(Identity.Name(second, entities, caster), Is.EqualTo("Another Name"));
            Assert.That(Identity.Name(victim, entities, caster), Is.EqualTo("A False Name"));

            var otherCaster = new CovenApplyGlamourEvent { Performer = stranger, Target = victim };
            entities.EventBus.RaiseEvent(EventSource.Local, otherCaster);
            Assert.That(otherCaster.Handled, Is.False);
            Assert.That(Identity.Name(victim, entities, caster), Is.EqualTo("A False Name"));

            var remove = new CovenApplyGlamourEvent { Performer = caster, Target = victim };
            entities.EventBus.RaiseEvent(EventSource.Local, remove);
            Assert.That(remove.Handled, Is.True);
            Assert.That(entities.HasComponent<CovenGlamourComponent>(victim), Is.False);
            Assert.That(entities.HasComponent<CovenGlamourComponent>(second), Is.True);

            var rule = entities.SpawnAtPosition("Coven", map.GridCoords);
            var selection = entities.GetComponent<AntagSelectionComponent>(rule);
            var definition = selection.Definitions.Single(def => def.PrefRoles.Any(role => role.Id == "covenIllusionist"));
            Assert.That(definition.MindRoles!.Any(role => role.Id == "MindRoleCovenIllusionist"), Is.True);
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClothingChangesWithViewerAndRestores()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = server.System<InventorySystem>();
        EntityUid observer = default;
        EntityUid victim = default;
        NetEntity victimNet = default;
        NetEntity configureNet = default;
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);

        await server.WaitAssertion(() =>
        {
            observer = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            victim = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            victimNet = entities.GetNetEntity(victim);
            server.PlayerMan.SetAttachedEntity(session, observer);
            var illusionist = entities.AddComponent<CovenIllusionistComponent>(observer);
            var configure = illusionist.ConfigureAction!.Value;
            configureNet = entities.GetNetEntity(configure);
            var action = entities.GetComponent<ActionComponent>(configure);
            var open = new CovenConfigureGlamourEvent();
            server.System<SharedActionsSystem>().PerformAction((observer, null), (configure, action), open);
            Assert.That(open.Handled, Is.True);
            var glamour = entities.AddComponent<CovenGlamourComponent>(victim);
            glamour.Name = "A False Name";
            glamour.Clothing["head"] = "ClothingHeadHatBeret";
            entities.Dirty(victim, glamour);
            Assert.That(inventory.TryGetSlotEntity(victim, "head", out _), Is.False);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var configure = client.EntMan.GetEntity(configureNet);
            Assert.That(client.System<SharedUserInterfaceSystem>().IsUiOpen(configure, CovenGlamourUiKey.Key), Is.True);
            var target = client.EntMan.GetEntity(victimNet);
            var slots = client.EntMan.GetComponent<InventorySlotsComponent>(target);
            Assert.That(slots.VisualLayerKeys.TryGetValue("head", out var layers) && layers.Count > 0, Is.True);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(target);
            Assert.That(layers!.Any(key => sprite[key].ActualRsi?.Path.ToString().Contains("beret.rsi") == true), Is.True);
        });

        await server.WaitAssertion(() => server.PlayerMan.SetAttachedEntity(session, victim));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var target = client.EntMan.GetEntity(victimNet);
            var slots = client.EntMan.GetComponent<InventorySlotsComponent>(target);
            Assert.That(!slots.VisualLayerKeys.TryGetValue("head", out var layers) || layers.Count == 0, Is.True);
        });

        await server.WaitAssertion(() =>
        {
            server.PlayerMan.SetAttachedEntity(session, observer);
            var hat = entities.SpawnAtPosition("ClothingHeadHatCaptain", map.GridCoords);
            Assert.That(inventory.TryEquip(victim, hat, "head", force: true), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var target = client.EntMan.GetEntity(victimNet);
            var slots = client.EntMan.GetComponent<InventorySlotsComponent>(target);
            Assert.That(slots.VisualLayerKeys.TryGetValue("head", out var layers) && layers.Count > 0, Is.True);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(target);
            Assert.That(layers!.Any(key => sprite[key].ActualRsi?.Path.ToString().Contains("beret.rsi") == true), Is.True);
        });

        await server.WaitAssertion(() => server.PlayerMan.SetAttachedEntity(session, victim));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var target = client.EntMan.GetEntity(victimNet);
            var slots = client.EntMan.GetComponent<InventorySlotsComponent>(target);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(target);
            Assert.That(slots.VisualLayerKeys["head"].Any(key => sprite[key].ActualRsi?.Path.ToString().Contains("captain.rsi") == true), Is.True);
        });

        await server.WaitAssertion(() =>
        {
            server.PlayerMan.SetAttachedEntity(session, observer);
            Assert.That(inventory.TryUnequip(victim, "head", force: true), Is.True);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var target = client.EntMan.GetEntity(victimNet);
            var slots = client.EntMan.GetComponent<InventorySlotsComponent>(target);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(target);
            Assert.That(slots.VisualLayerKeys["head"].Any(key => sprite[key].ActualRsi?.Path.ToString().Contains("beret.rsi") == true), Is.True);
        });

        await server.WaitAssertion(() =>
        {
            var hat = entities.SpawnAtPosition("ClothingHeadHatCaptain", map.GridCoords);
            Assert.That(inventory.TryEquip(victim, hat, "head", force: true), Is.True);
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() => entities.RemoveComponent<CovenGlamourComponent>(victim));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var target = client.EntMan.GetEntity(victimNet);
            var slots = client.EntMan.GetComponent<InventorySlotsComponent>(target);
            Assert.That(slots.VisualLayerKeys.TryGetValue("head", out var layers) && layers.Count > 0, Is.True);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(target);
            Assert.That(layers!.Any(key => sprite[key].ActualRsi?.Path.ToString().Contains("captain.rsi") == true), Is.True);
        });
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
