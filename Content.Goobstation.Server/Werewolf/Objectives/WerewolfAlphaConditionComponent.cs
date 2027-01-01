// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Server.Werewolf.Objectives;

/// <summary>
/// Objective: take control of the station. Every member of command has to be dead or a werewolf,
/// and the alpha has to be alive.
/// </summary>
[RegisterComponent]
public sealed partial class WerewolfAlphaConditionComponent : Component;
