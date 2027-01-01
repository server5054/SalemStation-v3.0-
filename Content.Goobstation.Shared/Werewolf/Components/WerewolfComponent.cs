// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Polymorph;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Goobstation.Shared.Werewolf.Components;

/// <summary>
/// Marks the humanoid body of a werewolf (lycanthrope).
/// This component stays on the humanoid body for the whole round and holds the werewolf's state,
/// while the wolf form is a separate polymorphed entity with <see cref="WerewolfFormComponent"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WerewolfComponent : Component
{
    /// <summary>
    /// Whether this werewolf was converted by another werewolf's curse (a "Converted Werewolf"),
    /// rather than being the original antagonist.
    /// Converted werewolves can be cured with wolfsbane, transform at random and cannot bestow the curse.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Converted;

    /// <summary>
    /// How many more people this werewolf may bestow the curse upon.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int CursesRemaining = 5;

    /// <summary>
    /// The polymorph used to turn into the wolf form.
    /// </summary>
    [DataField]
    public ProtoId<PolymorphPrototype> Polymorph = "WerewolfForm";

    /// <summary>
    /// The current wolf form entity, if transformed.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? WolfForm;

    [DataField]
    public EntProtoId TransformAction = "ActionWerewolfTransform";

    [DataField, AutoNetworkedField]
    public EntityUid? TransformActionEntity;

    /// <summary>
    /// Fraction of the maximum hunger drained when turning from humanoid into the wolf form.
    /// </summary>
    [DataField]
    public float TransformHungerCost = 0.5f;

    /// <summary>
    /// How long the transformation takes.
    /// </summary>
    [DataField]
    public TimeSpan TransformDelay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The recharge of the transformation, applied to the transform action of the new form.
    /// </summary>
    [DataField]
    public TimeSpan TransformCooldown = TimeSpan.FromSeconds(90);

    /// <summary>
    /// Damage modifiers applied while in humanoid form (holy vulnerability).
    /// </summary>
    [DataField]
    public ProtoId<DamageModifierSetPrototype> ModifierSet = "WerewolfHumanoid";

    /// <summary>
    /// Healing applied every <see cref="RegenInterval"/> while critical.
    /// Three times what a zombie heals in crit (its PassiveHealing times PassiveHealingCritMultiplier);
    /// damage types zombies don't heal use the same rate as their other types.
    /// </summary>
    [DataField]
    public DamageSpecifier CritRegen = new()
    {
        DamageDict =
        {
            ["Blunt"] = -30,
            ["Slash"] = -15,
            ["Piercing"] = -15,
            ["Heat"] = -15,
            ["Shock"] = -15,
            ["Cold"] = -15,
            ["Caustic"] = -15,
            ["Poison"] = -15,
            ["Radiation"] = -15,
            ["Asphyxiation"] = -15,
            ["Bloodloss"] = -15,
        },
    };

    [DataField]
    public TimeSpan RegenInterval = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextRegen;

    /// <summary>
    /// Set when something killed this body outright without silver restraints; undone on the next update.
    /// </summary>
    [DataField]
    public bool RejectDeath;

    /// <summary>
    /// Whether we added the scent tracker ourselves (so curing removes it again).
    /// </summary>
    [DataField]
    public bool AddedScentTracker;

    #region Converted werewolves

    /// <summary>
    /// When the cursed person turns into a werewolf for the first time.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? FirstTransformAt;

    /// <summary>
    /// The delay between being cursed and the first, forced transformation.
    /// </summary>
    [DataField]
    public TimeSpan FirstTransformDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long the first forced transformation lasts before they can change back.
    /// </summary>
    [DataField]
    public TimeSpan FirstTransformDuration = TimeSpan.FromSeconds(120);

    /// <summary>
    /// When the next random, involuntary transformation happens.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? NextRandomTransform;

    [DataField]
    public TimeSpan RandomTransformIntervalMin = TimeSpan.FromMinutes(8);

    [DataField]
    public TimeSpan RandomTransformIntervalMax = TimeSpan.FromMinutes(20);

    [DataField]
    public TimeSpan RandomTransformDurationMin = TimeSpan.FromSeconds(120);

    [DataField]
    public TimeSpan RandomTransformDurationMax = TimeSpan.FromSeconds(360);

    #endregion
}
