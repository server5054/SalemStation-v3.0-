// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server.Werewolf;
using Content.Goobstation.Server.Werewolf.Objectives;
using Content.Goobstation.Shared.Werewolf;
using Content.Goobstation.Shared.Werewolf.Components;
using Content.Server.Body.Components;
using Content.Server.Revolutionary.Components;
using Content.Server.Speech.Components;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Goobstation.Maths.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Goobstation.Werewolf;

[TestFixture]
public sealed class WerewolfTest
{
    private const string Host = "MobHuman";
    private const string WolfPrototype = "MobWerewolf";

    /// <summary>
    /// Makes a human a werewolf, transforms them into the wolf form and back,
    /// checks that the wolf can't die without silver, and curses/cures a second human.
    /// </summary>
    [Test]
    public async Task WerewolfTransformTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.ResolveDependency<IEntityManager>();
        var werewolfSys = entMan.System<WerewolfSystem>();
        var mobState = entMan.System<MobStateSystem>();
        var damageable = entMan.System<DamageableSystem>();

        var human = EntityUid.Invalid;
        var wolf = EntityUid.Invalid;
        var victim = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            human = entMan.SpawnEntity(Host, map.GridCoords);
            var comp = entMan.EnsureComponent<WerewolfComponent>(human);

            Assert.That(comp.TransformActionEntity, Is.Not.Null, "Werewolf didn't get the transform action");

            var result = werewolfSys.TransformToWolf((human, comp), null, null);
            Assert.That(result, Is.Not.Null, "Werewolf failed to transform");
            wolf = result!.Value;
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<WerewolfComponent>(human);
            Assert.That(comp.WolfForm, Is.EqualTo(wolf));
            Assert.That(entMan.GetComponent<MetaDataComponent>(wolf).EntityPrototype?.ID, Is.EqualTo(WolfPrototype));

            var form = entMan.GetComponent<WerewolfFormComponent>(wolf);
            Assert.That(form.Humanoid, Is.EqualTo(human));
            Assert.That(form.RevertActionEntity, Is.Not.Null, "Wolf form didn't get the revert action");
            Assert.That(form.CurseActionEntity, Is.Not.Null, "Original werewolf didn't get the curse action");

            // Massive damage only puts an unrestrained werewolf in crit.
            var damage = new DamageSpecifier { DamageDict = { ["Slash"] = 2000 } };
            damageable.TryChangeDamage(wolf, damage, true);
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsDead(wolf), Is.False, "Werewolf died without silver restraints");
            Assert.That(mobState.IsCritical(wolf), Is.True);
        });

        await server.WaitPost(() =>
        {
            var form = entMan.GetComponent<WerewolfFormComponent>(wolf);
            var reverted = werewolfSys.Revert((wolf, form));
            Assert.That(reverted, Is.EqualTo(human), "Werewolf failed to revert");
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WerewolfComponent>(human).WolfForm, Is.Null);
            Assert.That(entMan.Deleted(wolf) || entMan.IsQueuedForDeletion(wolf), Is.True);
        });

        // Curse and cure someone else.
        await server.WaitPost(() =>
        {
            victim = entMan.SpawnEntity(Host, map.GridCoords);
            Assert.That(werewolfSys.Curse(victim), Is.True);

            var converted = entMan.GetComponent<WerewolfComponent>(victim);
            Assert.That(converted.Converted, Is.True);
            Assert.That(converted.FirstTransformAt, Is.Not.Null);
            Assert.That(converted.TransformActionEntity, Is.Null, "Converted werewolves only transform at will after their first transformation");

            // Original werewolves can't be cured, converted ones can.
            Assert.That(werewolfSys.Cure(human), Is.False);
            Assert.That(werewolfSys.Cure(victim), Is.True);
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WerewolfComponent>(victim), Is.False);
            Assert.That(entMan.HasComponent<WerewolfComponent>(human), Is.True);
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(human);
            entMan.DeleteEntity(victim);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Thrashing hits each creature once, never the werewolf, and drops any cuffs that aren't silver.
    /// </summary>
    [Test]
    public async Task WerewolfThrashTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var cuffable = entMan.System<SharedCuffableSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var sys = entMan.System<WerewolfSystem>();

        EntityUid wolf = default, victim = default, cuffs = default, silver = default;
        await server.WaitPost(() =>
        {
            wolf = SpawnWolf(entMan, sys, map.GridCoords);
            victim = entMan.SpawnEntity(Host, map.GridCoords);
            cuffs = entMan.SpawnEntity("Handcuffs", map.GridCoords);
            silver = entMan.SpawnEntity("HandcuffsSilver", map.GridCoords);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(cuffable.TryAddNewCuffs(wolf, victim, cuffs), Is.True);
            Assert.That(sys.IsCuffed(wolf), Is.True);

            entMan.EventBus.RaiseLocalEvent(wolf, new WerewolfThrashEvent { Performer = wolf });

            Assert.That(sys.IsCuffed(wolf), Is.False, "Thrashing didn't drop the handcuffs");
            Assert.That(hands.IsHolding(wolf, cuffs), Is.False, "Cuffs ended up in the werewolf's hands");
            Assert.That(entMan.GetComponent<DamageableComponent>(wolf).TotalDamage, Is.EqualTo(FixedPoint2.Zero), "Werewolf hurt itself");

            var expected = entMan.GetComponent<MeleeWeaponComponent>(wolf).Damage.GetTotal();
            var dealt = entMan.GetComponent<DamageableComponent>(victim).TotalDamage;
            Assert.That(dealt, Is.GreaterThan(FixedPoint2.Zero), "Thrashing didn't hurt the victim");
            Assert.That(dealt, Is.LessThanOrEqualTo(expected), "Thrashing hit the victim more than once");

            Assert.That(cuffable.TryAddNewCuffs(wolf, victim, silver), Is.True);
            entMan.EventBus.RaiseLocalEvent(wolf, new WerewolfThrashEvent { Performer = wolf });
            Assert.That(sys.IsSilverRestrained(wolf), Is.True, "Thrashing broke silver handcuffs");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Direct kills (e.g. succumbing) don't stick without silver, crit regenerates, and deaths in silver are permanent.
    /// </summary>
    [Test]
    public async Task WerewolfDeathTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mobState = entMan.System<MobStateSystem>();
        var damageable = entMan.System<DamageableSystem>();
        var cuffable = entMan.System<SharedCuffableSystem>();
        var sys = entMan.System<WerewolfSystem>();

        EntityUid wolf = default, helper = default, silver = default;
        var before = FixedPoint2.Zero;
        await server.WaitPost(() =>
        {
            wolf = SpawnWolf(entMan, sys, map.GridCoords);
            helper = entMan.SpawnEntity(Host, map.GridCoords);
            silver = entMan.SpawnEntity("HandcuffsSilver", map.GridCoords);
            damageable.TryChangeDamage(wolf, new DamageSpecifier { DamageDict = { ["Slash"] = 450 } }, true);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsCritical(wolf), Is.True);
            mobState.ChangeMobState(wolf, MobState.Dead);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsCritical(wolf), Is.True, "Werewolf was killed without silver");
            before = entMan.GetComponent<DamageableComponent>(wolf).TotalDamage;
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            var healed = before - entMan.GetComponent<DamageableComponent>(wolf).TotalDamage;
            Assert.That(healed.Float(), Is.InRange(40f, 80f), "Expected about 15 slash damage healed per second");

            Assert.That(cuffable.TryAddNewCuffs(wolf, helper, silver), Is.True);
            damageable.TryChangeDamage(wolf, new DamageSpecifier { DamageDict = { ["Slash"] = 600 } }, true);
            Assert.That(mobState.IsDead(wolf), Is.True, "Werewolf survived in silver restraints");

            cuffable.Uncuff(wolf, null, silver);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() => Assert.That(mobState.IsDead(wolf), Is.True, "Dead werewolf came back once the silver was removed"));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Checks colors, language, clothing, resistances, diet, species blacklist and the alpha objective's progress.
    /// </summary>
    [Test]
    public async Task WerewolfTraitsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var sys = entMan.System<WerewolfSystem>();
        var humanoidSys = entMan.System<SharedHumanoidAppearanceSystem>();
        var damageable = entMan.System<DamageableSystem>();
        var inventory = entMan.System<InventorySystem>();
        var body = entMan.System<SharedBodySystem>();

        await server.WaitAssertion(() =>
        {
            // Bald: default fur.
            var bald = SpawnWolf(entMan, sys, map.GridCoords);
            Assert.That(entMan.GetComponent<WerewolfFormComponent>(bald).FurColor, Is.EqualTo(Color.FromHex("#7a4f3a")));

            // Otherwise hair and eye colors carry over.
            var human = entMan.SpawnEntity(Host, map.GridCoords);
            var appearance = entMan.GetComponent<HumanoidAppearanceComponent>(human);
            humanoidSys.AddMarking(human, "HumanHairAfro", Color.Gold, true, true, appearance);
            appearance.EyeColor = Color.Lime;
            var wolf = sys.TransformToWolf((human, entMan.EnsureComponent<WerewolfComponent>(human)), null, null)!.Value;
            var form = entMan.GetComponent<WerewolfFormComponent>(wolf);
            Assert.That(form.FurColor, Is.EqualTo(Color.Gold));
            Assert.That(form.EyeColor, Is.EqualTo(Color.Lime));

            // Speaks the Dog language, without an accent mangling it.
            var speaker = entMan.GetComponent<LanguageSpeakerComponent>(wolf);
            Assert.That(speaker.CurrentLanguage.ToString(), Is.EqualTo("Dog"));
            Assert.That(speaker.SpokenLanguages.Select(l => l.Id), Is.EquivalentTo(new[] { "Dog" }));
            Assert.That(entMan.HasComponent<ReplacementAccentComponent>(wolf), Is.False);

            foreach (var slot in new[] { "jumpsuit", "gloves", "shoes", "outerClothing", "ears", "neck", "belt", "head" })
            {
                Assert.That(inventory.HasSlot(wolf, slot), Is.False, $"Werewolf can wear something in {slot}");
            }

            // Every stomach can process raw food.
            var stomachs = body.GetBodyOrganEntityComps<StomachComponent>(wolf);
            Assert.That(stomachs, Is.Not.Empty);
            foreach (var stomach in stomachs)
            {
                Assert.That(stomach.Comp1.SpecialDigestible, Is.Null);
                Assert.That(entMan.GetComponent<MetabolizerComponent>(stomach).MetabolizerTypes!.Select(t => t.Id), Does.Contain("Animal"));
            }

            foreach (var (type, taken) in new[]
                     {
                         ("Blunt", 10f), ("Slash", 10f), ("Piercing", 10f), ("Heat", 10f), ("Cold", 10f),
                         ("Caustic", 10f), ("Shock", 10f), ("Poison", 20f),
                     })
            {
                var old = entMan.GetComponent<DamageableComponent>(wolf).TotalDamage;
                damageable.TryChangeDamage(wolf, new DamageSpecifier { DamageDict = { [type] = 40 } }, canMiss: false);
                var dealt = entMan.GetComponent<DamageableComponent>(wolf).TotalDamage - old;
                Assert.That(dealt.Float(), Is.EqualTo(taken).Within(0.5f), $"Wrong {type} resistance");
            }

            // Plasmamen can't be cursed.
            var plasmaman = entMan.SpawnEntity("MobPlasmaman", map.GridCoords);
            Assert.That(sys.Curse(plasmaman), Is.False);
            Assert.That(entMan.HasComponent<WerewolfComponent>(plasmaman), Is.False);

            // The station is controlled once all of command is dead or cursed.
            var objectives = entMan.System<WerewolfObjectiveSystem>();
            var head = entMan.SpawnEntity(Host, map.GridCoords);
            var otherHead = entMan.SpawnEntity(Host, map.GridCoords);
            entMan.EnsureComponent<CommandStaffComponent>(head);
            entMan.EnsureComponent<CommandStaffComponent>(otherHead);
            Assert.That(objectives.GetCommandControl(), Is.EqualTo(0f));
            Assert.That(sys.Curse(head), Is.True);
            Assert.That(objectives.GetCommandControl(), Is.EqualTo(0.5f));
            entMan.System<MobStateSystem>().ChangeMobState(otherHead, MobState.Dead);
            Assert.That(objectives.GetCommandControl(), Is.EqualTo(1f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Spawns the werewolf's entities with a connected client, which fails on missing sprites, and checks the crate's contents.
    /// </summary>
    [Test]
    public async Task WerewolfItemsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid crate = default, wolf = default;
        await server.WaitPost(() =>
        {
            foreach (var proto in new[] { "HandcuffsSilver", "Wolfsbane", "WolfsbaneSeeds", "WoodenStake" })
            {
                entMan.SpawnEntity(proto, map.GridCoords);
            }

            crate = entMan.SpawnEntity("CrateMonstrousRepellent", map.GridCoords);
            wolf = SpawnWolf(entMan, entMan.System<WerewolfSystem>(), map.GridCoords);
            entMan.System<SharedTransformSystem>().SetCoordinates(pair.Player!.AttachedEntity!.Value, map.GridCoords);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var contents = entMan.System<SharedContainerSystem>().GetContainer(crate, "entity_storage").ContainedEntities
                .GroupBy(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype!.ID)
                .ToDictionary(g => g.Key, g => g.Count());
            Assert.That(contents, Is.EquivalentTo(new Dictionary<string, int>
            {
                ["WolfsbaneSeeds"] = 2, ["FoodGarlic"] = 2, ["WoodenStake"] = 4, ["FoodShakerSalt"] = 2,
            }));
        });

        // The client colors the wolf's fur.
        await pair.Client.WaitAssertion(() =>
        {
            var clientWolf = pair.ToClientUid(wolf);
            var sprite = pair.Client.EntMan.GetComponent<SpriteComponent>(clientWolf);
            var sprites = pair.Client.EntMan.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((clientWolf, sprite), WerewolfVisualLayers.Fur, out var layer, false), Is.True);
            Assert.That(sprite[layer].Color, Is.EqualTo(entMan.GetComponent<WerewolfFormComponent>(wolf).FurColor));
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnWolf(IEntityManager entMan, WerewolfSystem sys, EntityCoordinates coords)
    {
        var human = entMan.SpawnEntity(Host, coords);
        var wolf = sys.TransformToWolf((human, entMan.EnsureComponent<WerewolfComponent>(human)), null, null);
        Assert.That(wolf, Is.Not.Null, "Werewolf failed to transform");
        return wolf!.Value;
    }
}
