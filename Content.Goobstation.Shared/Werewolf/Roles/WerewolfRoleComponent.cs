// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles.Components;

namespace Content.Goobstation.Shared.Werewolf.Roles;

/// <summary>
/// Mind role of an original werewolf antagonist.
/// </summary>
[RegisterComponent]
public sealed partial class WerewolfRoleComponent : BaseMindRoleComponent
{
    /// <summary>
    /// How many people this werewolf has cursed into their pack.
    /// </summary>
    [DataField]
    public int PackSize;
}
