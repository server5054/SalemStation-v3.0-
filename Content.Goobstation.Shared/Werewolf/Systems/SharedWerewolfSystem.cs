// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Religion.Nullrod;
using Content.Goobstation.Shared.Werewolf.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.Werewolf.Systems;

/// <summary>
/// Werewolf logic that runs on both client and server: damage modifiers and holy weakness.
/// </summary>
public abstract partial class SharedWerewolfSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WerewolfComponent, DamageModifyEvent>(OnHumanoidDamageModify);
        SubscribeLocalEvent<WerewolfFormComponent, DamageModifyEvent>(OnFormDamageModify);
        SubscribeLocalEvent<WerewolfComponent, DamageUnholyEvent>(OnHumanoidUnholy);
        SubscribeLocalEvent<WerewolfFormComponent, DamageUnholyEvent>(OnFormUnholy);
    }

    /// <summary>
    /// Whether this entity is a werewolf in either form.
    /// </summary>
    public bool IsWerewolf(EntityUid uid)
    {
        return HasComp<WerewolfComponent>(uid) || HasComp<WerewolfFormComponent>(uid);
    }

    private void OnHumanoidDamageModify(Entity<WerewolfComponent> ent, ref DamageModifyEvent args)
    {
        ApplyModifierSet(ent.Comp.ModifierSet, args);
    }

    private void OnFormDamageModify(Entity<WerewolfFormComponent> ent, ref DamageModifyEvent args)
    {
        ApplyModifierSet(ent.Comp.ModifierSet, args);
    }

    private void ApplyModifierSet(ProtoId<DamageModifierSetPrototype> setId, DamageModifyEvent args)
    {
        if (!_proto.TryIndex(setId, out var set))
            return;

        args.Damage = DamageSpecifier.ApplyModifierSet(args.Damage, set);
    }

    // Lycanthropes are creatures of the night: holy damage always hurts them.
    private void OnHumanoidUnholy(Entity<WerewolfComponent> ent, ref DamageUnholyEvent args)
    {
        args.ShouldTakeHoly = true;
    }

    private void OnFormUnholy(Entity<WerewolfFormComponent> ent, ref DamageUnholyEvent args)
    {
        args.ShouldTakeHoly = true;
    }
}
