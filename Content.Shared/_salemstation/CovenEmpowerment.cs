using Content.Shared.Actions;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.CovenEmpowerment;

[RegisterComponent, NetworkedComponent]
public sealed partial class CovenEmpoweredComponent : Component
{
    [DataField] public EntityUid? SmiteAction;
    [DataField] public EntityUid? BroadcastAction;
    public bool BoostingZombies;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class CovenEmpoweredZombieComponent : Component;

public sealed class CovenEmpoweredZombieSystem : EntitySystem
{
    [Dependency] private readonly MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CovenEmpoweredZombieComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<CovenEmpoweredZombieComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<CovenEmpoweredZombieComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
    }

    private void OnStartup(EntityUid uid, CovenEmpoweredZombieComponent component, ComponentStartup args)
        => _movement.RefreshMovementSpeedModifiers(uid);

    private void OnShutdown(EntityUid uid, CovenEmpoweredZombieComponent component, ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(uid))
            _movement.RefreshMovementSpeedModifiers(uid);
    }

    private void OnSpeed(EntityUid uid, CovenEmpoweredZombieComponent component, RefreshMovementSpeedModifiersEvent args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(1.25f, bypassImmunity: true);
    }
}

public sealed partial class CovenSmiteEvent : EntityTargetActionEvent;
public sealed partial class CovenBroadcastEvent : InstantActionEvent;

[Serializable, NetSerializable]
public enum CovenBroadcastUiKey : byte { Key }

[Serializable, NetSerializable]
public sealed class CovenBroadcastMessage(string sender, string message) : BoundUserInterfaceMessage
{
    public readonly string Sender = sender;
    public readonly string Message = message;
}
