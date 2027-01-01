using Content.Server.Chat.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Actions;
using Content.Shared.Coordinates;
using Content.Shared.CovenHexAbilityEvents;
using Content.Shared.CovenHexed;
using Content.Shared.CovenHexMaster;
using Content.Shared.CovenEmpowerment;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server.CovenHexAbilitySystem;

public sealed class CovenHexAbilitySystem : EntitySystem
{
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly IGameTiming _gameTiming = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    private const string ActionHexPlayer = "ActionHexPlayer";
    private const string ActionTriggerHex = "ActionTriggerHex";
    private const string FlameEffect = "CovenHexFlame";
    private const float FuseSeconds = 300f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CovenHexPlayerActionEvent>(OnMarkPlayer);
        SubscribeLocalEvent<CovenTriggerHexActionEvent>(OnMarkIgnite);
        SubscribeLocalEvent<CovenHexMasterComponent, ComponentInit>(OnCovenHexMasterInit);
        SubscribeLocalEvent<CovenHexMasterComponent, ComponentShutdown>(OnMasterShutdown);
        SubscribeLocalEvent<CovenHexMasterComponent, MobStateChangedEvent>(OnMasterStateChanged);
    }

    private void OnCovenHexMasterInit(EntityUid uid, CovenHexMasterComponent component, ref ComponentInit args)
    {
        _actions.AddAction(uid, ref component.ActionHexPlayerEntity, ActionHexPlayer);
        _actions.AddAction(uid, ref component.ActionTriggerHexEntity, ActionTriggerHex);
        Dirty(uid, component);
    }

    private void OnMarkPlayer(CovenHexPlayerActionEvent args)
    {
        if (args.Handled || !HasComp<CovenHexMasterComponent>(args.Performer))
            return;

        if (args.Target == args.Performer ||
            !HasComp<DamageableComponent>(args.Target) ||
            !HasComp<MobStateComponent>(args.Target) ||
            !TryComp<MindContainerComponent>(args.Target, out var mind) || !mind.HasMind)
        {
            _popup.PopupEntity(Loc.GetString("coven-hex-invalid-target"), args.Performer, args.Performer);
            return;
        }

        EnsureComp<CovenHexedComponent>(args.Target);
        _popup.PopupEntity(Loc.GetString("coven-hex-marked"), args.Performer, args.Performer);
        args.Handled = true;
    }

    private void OnMarkIgnite(CovenTriggerHexActionEvent args)
    {
        if (args.Handled || !TryComp<CovenHexMasterComponent>(args.Performer, out var master) ||
            _mobState.IsDead(args.Performer))
            return;

        var activatedAny = false;
        var detonationTime = _gameTiming.CurTime + TimeSpan.FromSeconds(FuseSeconds);
        var query = EntityQueryEnumerator<CovenHexedComponent>();
        while (query.MoveNext(out _, out var mark))
        {
            if (mark.TimerStarted)
                continue;

            mark.Caster = args.Performer;
            mark.DetonationTime = detonationTime;
            mark.TimerStarted = true;
            activatedAny = true;
        }

        if (!activatedAny)
        {
            _popup.PopupEntity(Loc.GetString("coven-hex-no-marks"), args.Performer, args.Performer);
            return;
        }

        var channeling = EnsureComp<CovenHexChannelingComponent>(args.Performer);
        channeling.EndTime = detonationTime;

        if (master.HexFlameEntity is not { } flame || !TryComp<TimedDespawnComponent>(flame, out var timer))
        {
            flame = Spawn(FlameEffect, args.Performer.ToCoordinates());
            master.HexFlameEntity = flame;
            timer = Comp<TimedDespawnComponent>(flame);
        }

        timer.Lifetime = FuseSeconds;
        _chat.DispatchGlobalAnnouncement(
            Loc.GetString("coven-hex-bomb-announcement"),
            Loc.GetString("coven-hex-bomb-announcement-sender"),
            colorOverride: Color.Red);
        args.Handled = true;
    }

    private void OnMasterStateChanged(EntityUid uid, CovenHexMasterComponent component, MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            CancelCountdown(uid, component);
    }

    private void OnMasterShutdown(EntityUid uid, CovenHexMasterComponent component, ref ComponentShutdown args)
    {
        CancelCountdown(uid, component);
    }

    private void CancelCountdown(EntityUid uid, CovenHexMasterComponent master)
    {
        var query = EntityQueryEnumerator<CovenHexedComponent>();
        while (query.MoveNext(out _, out var mark))
        {
            if (!mark.TimerStarted || mark.Caster != uid)
                continue;

            mark.TimerStarted = false;
            mark.Caster = null;
            mark.DetonationTime = default;
        }

        EndChanneling(uid, master);
    }

    private void EndChanneling(EntityUid uid, CovenHexMasterComponent master)
    {
        RemComp<CovenHexChannelingComponent>(uid);
        if (master.HexFlameEntity is { } flame && !TerminatingOrDeleted(flame))
            QueueDel(flame);
        master.HexFlameEntity = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<CovenHexedComponent, DamageableComponent>();
        while (query.MoveNext(out var victim, out var mark, out _))
        {
            if (!mark.TimerStarted || _gameTiming.CurTime < mark.DetonationTime)
                continue;

            var damage = new DamageSpecifier();
            damage.DamageDict.Add("Heat", 100);
            if (_damageable.TryChangeDamage(victim, damage, ignoreResistances: true, origin: mark.Caster))
                Spawn(FlameEffect, victim.ToCoordinates());

            if (mark.Caster is { } caster && HasComp<CovenEmpoweredComponent>(caster))
                _explosion.QueueExplosion(victim, "DemolitionCharge", 360, 10, 120, user: caster);

            RemCompDeferred<CovenHexedComponent>(victim);
        }

        var channelingQuery = EntityQueryEnumerator<CovenHexMasterComponent, CovenHexChannelingComponent>();
        while (channelingQuery.MoveNext(out var caster, out var master, out var channeling))
        {
            if (_gameTiming.CurTime >= channeling.EndTime)
                EndChanneling(caster, master);
        }
    }
}
