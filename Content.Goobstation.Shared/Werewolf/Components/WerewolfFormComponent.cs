// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Goobstation.Shared.Werewolf.Components;

/// <summary>
/// The wolf form of a werewolf. The humanoid body (with <see cref="WerewolfComponent"/>) is kept
/// paused while this form exists and is restored when reverting.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class WerewolfFormComponent : Component
{
    /// <summary>
    /// The humanoid body this wolf came from.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Humanoid;

    /// <summary>
    /// Fur color, taken from the humanoid's hair. Stays at this default if they are bald.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color FurColor = Color.FromHex("#7a4f3a");

    /// <summary>
    /// Eye color, taken from the humanoid.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color EyeColor = Color.FromHex("#ff2f2f");

    /// <summary>
    /// Actions every werewolf gets in this form.
    /// </summary>
    [DataField]
    public List<EntProtoId> Actions = new()
    {
        "ActionWerewolfRevert",
        "ActionWerewolfPounce",
        "ActionWerewolfToss",
        "ActionWerewolfThrash",
        "ActionWerewolfHowl",
    };

    /// <summary>
    /// Only given to werewolves that were not converted by someone else.
    /// </summary>
    [DataField]
    public EntProtoId CurseAction = "ActionWerewolfBestowCurse";

    [DataField]
    public List<EntityUid> ActionEntities = new();

    [DataField]
    public EntityUid? RevertActionEntity;

    [DataField]
    public ProtoId<DamageModifierSetPrototype> ModifierSet = "Werewolf";

    /// <summary>
    /// Healing per bite of food eaten in this form.
    /// </summary>
    [DataField]
    public DamageSpecifier EatHeal = new()
    {
        DamageDict =
        {
            ["Blunt"] = -3,
            ["Slash"] = -3,
            ["Piercing"] = -3,
            ["Heat"] = -3,
            ["Cold"] = -3,
            ["Shock"] = -3,
            ["Caustic"] = -3,
            ["Poison"] = -3,
            ["Radiation"] = -3,
            ["Asphyxiation"] = -3,
            ["Bloodloss"] = -3,
            ["Cellular"] = -3,
            ["Holy"] = -0.5,
        },
    };

    /// <summary>
    /// The form may not be left voluntarily before this time (forced transformations).
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan? LockedUntil;

    /// <summary>
    /// When set, the form automatically reverts at this time (random transformations of converted werewolves).
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? AutoRevertAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextRegen;

    /// <inheritdoc cref="WerewolfComponent.RejectDeath"/>
    [DataField]
    public bool RejectDeath;

    [DataField]
    public EntityUid? CurseActionEntity;

    #region Abilities

    [DataField]
    public float PounceRange = 10f;

    [DataField]
    public float PounceSpeed = 15f;

    [DataField]
    public float TossDistance = 12f;

    [DataField]
    public float TossSpeed = 15f;

    [DataField]
    public float ThrashRange = 1.5f;

    [DataField]
    public TimeSpan ThrashKnockdown = TimeSpan.FromSeconds(2);

    [DataField]
    public float HowlRange = 4f;

    [DataField]
    public float HowlDistance = 6f;

    [DataField]
    public float HowlSpeed = 12f;

    [DataField]
    public TimeSpan CurseDelay = TimeSpan.FromSeconds(15);

    [DataField]
    public SoundSpecifier? HowlSound = new SoundPathSpecifier("/Audio/_DV/Voice/Vulpkanin/howl.ogg");

    [DataField]
    public SoundSpecifier? ThrashSound = new SoundCollectionSpecifier("AlienClaw");

    #endregion
}
