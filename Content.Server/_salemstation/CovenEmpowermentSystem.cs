using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.CovenNecromancy;
using Content.Shared.Database;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Chat;
using Content.Shared.CovenEmpowerment;
using Content.Shared.CovenIllusion;
using Content.Shared.CovenLeader;
using Content.Shared.CovenNecromancy;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Zombies;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.CovenEmpowerment;

public sealed class CovenEmpowermentSystem : EntitySystem
{
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IAdminLogManager _adminLog = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CovenEmpoweredComponent, ComponentStartup>(OnEmpowered);
        SubscribeLocalEvent<CovenEmpoweredComponent, ComponentShutdown>(OnEmpowermentEnded);
        SubscribeLocalEvent<CovenEmpoweredComponent, MobStateChangedEvent>(OnEmpoweredStateChanged);
        SubscribeLocalEvent<CovenZombieComponent, EntityZombifiedEvent>(OnZombieCreated);
        SubscribeLocalEvent<CovenZombieComponent, ComponentShutdown>(OnCovenZombieShutdown);
        SubscribeLocalEvent<CovenSmiteEvent>(OnSmite);
        SubscribeLocalEvent<CovenBroadcastEvent>(OnBroadcast);
        SubscribeLocalEvent<ActionComponent, CovenBroadcastMessage>(OnBroadcastMessage);
    }

    private void OnEmpoweredStateChanged(EntityUid uid, CovenEmpoweredComponent component, MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            RemCompDeferred<CovenEmpoweredComponent>(uid);
    }

    private void OnCovenZombieShutdown(EntityUid uid, CovenZombieComponent component, ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(uid))
            RemComp<CovenEmpoweredZombieComponent>(uid);
    }

    private void OnEmpowered(EntityUid uid, CovenEmpoweredComponent component, ComponentStartup args)
    {
        if (HasComp<CovenLeaderComponent>(uid))
            _actions.AddAction(uid, ref component.SmiteAction, "ActionCovenSmite");
        if (HasComp<CovenIllusionistComponent>(uid))
            _actions.AddAction(uid, ref component.BroadcastAction, "ActionCovenFakeBroadcast");
        if (HasComp<CovenNecromancerComponent>(uid))
        {
            component.BoostingZombies = true;
            RefreshZombies(true);
        }
    }

    private void OnEmpowermentEnded(EntityUid uid, CovenEmpoweredComponent component, ComponentShutdown args)
    {
        _actions.RemoveAction(uid, component.SmiteAction);
        _actions.RemoveAction(uid, component.BroadcastAction);
        if (component.BoostingZombies)
            RefreshZombies(false);
    }

    private void RefreshZombies(bool empowered)
    {
        var query = EntityQueryEnumerator<CovenZombieComponent, ZombieComponent>();
        while (query.MoveNext(out var zombie, out _, out _))
        {
            if (empowered)
                EnsureComp<CovenEmpoweredZombieComponent>(zombie);
            else
                RemComp<CovenEmpoweredZombieComponent>(zombie);
        }
    }

    private void OnZombieCreated(Entity<CovenZombieComponent> ent, ref EntityZombifiedEvent args)
    {
        var query = EntityQueryEnumerator<CovenNecromancerComponent, CovenEmpoweredComponent>();
        while (query.MoveNext(out var necromancer, out _, out _))
        {
            if (_mobState.IsDead(necromancer))
                continue;
            EnsureComp<CovenEmpoweredZombieComponent>(ent);
            break;
        }
    }

    private void OnSmite(CovenSmiteEvent args)
    {
        if (args.Handled || !HasComp<CovenEmpoweredComponent>(args.Performer) ||
            !HasComp<CovenLeaderComponent>(args.Performer) || _mobState.IsDead(args.Performer))
            return;

        if (!HasComp<DamageableComponent>(args.Target))
        {
            _popup.PopupEntity(Loc.GetString("coven-smite-invalid"), args.Performer, args.Performer);
            return;
        }

        var damage = new DamageSpecifier();
        damage.DamageDict.Add("Slash", 1000);
        if (_damage.TryChangeDamage(args.Target, damage, ignoreResistances: true, origin: args.Performer))
            args.Handled = true;
        else
            _popup.PopupEntity(Loc.GetString("coven-smite-invalid"), args.Performer, args.Performer);
    }

    private void OnBroadcast(CovenBroadcastEvent args)
    {
        if (!TryComp<CovenEmpoweredComponent>(args.Performer, out var empowered) ||
            !HasComp<CovenIllusionistComponent>(args.Performer) ||
            empowered.BroadcastAction != args.Action.Owner || _mobState.IsDead(args.Performer))
            return;

        _ui.TryOpenUi(args.Action.Owner, CovenBroadcastUiKey.Key, args.Performer);
    }

    private void OnBroadcastMessage(Entity<ActionComponent> ent, ref CovenBroadcastMessage args)
    {
        if (!TryComp<CovenEmpoweredComponent>(args.Actor, out var empowered) ||
            empowered.BroadcastAction != ent.Owner || !HasComp<CovenIllusionistComponent>(args.Actor) ||
            _mobState.IsDead(args.Actor))
            return;

        if (_actions.IsCooldownActive(ent.Comp, _timing.CurTime))
        {
            _popup.PopupEntity(Loc.GetString("coven-broadcast-cooldown"), args.Actor, args.Actor);
            return;
        }

        if (args.Sender == null || args.Message == null || args.Sender.Length > 80 || args.Message.Length > 500 ||
            args.Sender.Any(char.IsControl) || args.Message.Any(c => char.IsControl(c) && c != '\n'))
        {
            _popup.PopupEntity(Loc.GetString("coven-broadcast-invalid"), args.Actor, args.Actor);
            return;
        }

        var sender = args.Sender.Trim();
        var message = SharedChatSystem.SanitizeAnnouncement(args.Message, 500);
        if (string.IsNullOrWhiteSpace(sender) || string.IsNullOrWhiteSpace(message))
        {
            _popup.PopupEntity(Loc.GetString("coven-broadcast-invalid"), args.Actor, args.Actor);
            return;
        }

        _chat.DispatchGlobalAnnouncement(message, FormattedMessage.EscapeText(sender));
        _adminLog.Add(LogType.Chat, LogImpact.Low, $"Coven fake broadcast by {ToPrettyString(args.Actor):player} as {sender}: {message}");
        _actions.StartUseDelay((ent.Owner, ent.Comp));
        _ui.CloseUi(ent.Owner, CovenBroadcastUiKey.Key, args.Actor);
    }
}
