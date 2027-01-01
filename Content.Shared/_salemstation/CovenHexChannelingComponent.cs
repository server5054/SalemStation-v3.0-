using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CovenHexMaster;

[RegisterComponent, NetworkedComponent]
public sealed partial class CovenHexChannelingComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan EndTime;
}

public sealed class CovenHexChannelingSystem : EntitySystem
{
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CovenHexChannelingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<CovenHexChannelingComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<CovenHexChannelingComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
    }

    private void OnStartup(EntityUid uid, CovenHexChannelingComponent component, ComponentStartup args)
    {
        _blocker.UpdateCanMove(uid);
    }

    private void OnShutdown(EntityUid uid, CovenHexChannelingComponent component, ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(uid))
            _blocker.UpdateCanMove(uid);
    }

    private void OnUpdateCanMove(EntityUid uid, CovenHexChannelingComponent component, UpdateCanMoveEvent args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}
