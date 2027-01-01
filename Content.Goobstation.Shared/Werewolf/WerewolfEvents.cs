// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.Werewolf;

/// <summary>
/// Humanoid form: start turning into the wolf form.
/// </summary>
public sealed partial class WerewolfTransformEvent : InstantActionEvent;

/// <summary>
/// Wolf form: start turning back into the humanoid form.
/// </summary>
public sealed partial class WerewolfRevertEvent : InstantActionEvent;

public sealed partial class WerewolfPounceEvent : WorldTargetActionEvent;

public sealed partial class WerewolfTossEvent : EntityTargetActionEvent;

public sealed partial class WerewolfThrashEvent : InstantActionEvent;

public sealed partial class WerewolfHowlEvent : InstantActionEvent;

public sealed partial class WerewolfBestowCurseEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public sealed partial class WerewolfTransformDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WerewolfRevertDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WerewolfCurseDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WolfsbaneCureDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Sprite layers of the wolf form that are coloured after the humanoid's hair and eyes.
/// </summary>
[Serializable, NetSerializable]
public enum WerewolfVisualLayers : byte
{
    Fur,
    Eyes,
}
