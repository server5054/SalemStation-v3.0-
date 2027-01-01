// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared.Werewolf.Components;

/// <summary>
/// Entities with this component can't become werewolves, neither as the original antagonist nor through the curse.
/// Add it to a species' base mob to blacklist that species.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class LycanthropyImmuneComponent : Component;
