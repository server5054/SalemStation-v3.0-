// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared.Werewolf.Components;

/// <summary>
/// Used on a living converted werewolf to cure them of lycanthropy.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WolfsbaneComponent : Component
{
    [DataField]
    public TimeSpan CureDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether the wolfsbane is used up after a successful cure.
    /// </summary>
    [DataField]
    public bool Consumed = true;
}
