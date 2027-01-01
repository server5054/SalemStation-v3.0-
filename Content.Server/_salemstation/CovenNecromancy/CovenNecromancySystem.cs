using Content.Server.Zombies;
using Content.Shared.Actions;
using Content.Shared.CovenNecromancy;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;

namespace Content.Server.CovenNecromancy;

public sealed class CovenNecromancySystem : EntitySystem
{
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly ZombieSystem _zombies = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CovenNecromancerComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<CovenNecromancerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<CovenRaiseZombieActionEvent>(OnRaiseZombie);
    }

    private void OnInit(EntityUid uid, CovenNecromancerComponent component, ref ComponentInit args)
    {
        _actions.AddAction(uid, ref component.RaiseZombieAction, "ActionCovenRaiseZombie");
        Dirty(uid, component);
    }

    private void OnShutdown(EntityUid uid, CovenNecromancerComponent component, ref ComponentShutdown args)
    {
        _actions.RemoveAction(uid, component.RaiseZombieAction);
    }

    private void OnRaiseZombie(CovenRaiseZombieActionEvent args)
    {
        if (args.Handled || !HasComp<CovenNecromancerComponent>(args.Performer))
            return;

        if (_mobState.IsDead(args.Target) && _zombies.ZombifyEntity(args.Target, covenZombie: true) != null)
            args.Handled = true;
        else
            _popup.PopupEntity(Loc.GetString("coven-necromancer-invalid-target"), args.Performer, args.Performer);
    }
}
