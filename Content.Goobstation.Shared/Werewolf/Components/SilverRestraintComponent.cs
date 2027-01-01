// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared.Werewolf.Components;

/// <summary>
/// Restraints made of silver. A werewolf restrained by these can die, and cannot thrash out of them.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SilverRestraintComponent : Component;
