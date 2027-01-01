using Content.Shared.Actions;
using Robust.Shared.GameStates;

namespace Content.Shared.CovenNecromancy;

[RegisterComponent, NetworkedComponent]
public sealed partial class CovenNecromancerComponent : Component
{
    [DataField] public EntityUid? RaiseZombieAction;
}

public sealed partial class CovenRaiseZombieActionEvent : EntityTargetActionEvent;
