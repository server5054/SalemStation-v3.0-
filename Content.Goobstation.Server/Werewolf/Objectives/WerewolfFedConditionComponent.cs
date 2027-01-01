// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Nutrition.Components;

namespace Content.Goobstation.Server.Werewolf.Objectives;

/// <summary>
/// Objective: keep your stomach full until the end of the round.
/// </summary>
[RegisterComponent]
public sealed partial class WerewolfFedConditionComponent : Component
{
    /// <summary>
    /// The hunger level that counts as a full stomach.
    /// </summary>
    [DataField]
    public HungerThreshold Threshold = HungerThreshold.Okay;
}
