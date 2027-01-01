using Content.Server.Mind;
using Content.Server.MindSwapTracker;
using Content.Shared.Actions;
using Content.Shared.CovenHexAbilityEvents;
using Content.Shared.CovenLeader;
using Content.Shared.CovenMember;
using Content.Shared.Mind.Components;
using Content.Shared.Mindshield.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server.CovenLeaderMindSwap;

public sealed class CovenLeaderMindSwapSystem : EntitySystem
{
    [Dependency] private readonly MindSystem _minds = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    private const float SwapDuration = 30f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AntagMindSwapActionEvent>(OnMindSwapAction);
        SubscribeLocalEvent<CovenLeaderComponent, ComponentInit>(OnLeaderInit);
        SubscribeLocalEvent<MindSwapTrackerComponent, ComponentShutdown>(OnTrackerShutdown);
    }

    private void OnLeaderInit(EntityUid uid, CovenLeaderComponent component, ComponentInit args)
    {
        _actions.AddAction(uid, "ActionAntagMindSwap");
    }

    private void OnMindSwapAction(AntagMindSwapActionEvent args)
    {
        var caster = args.Performer;
        var target = args.Target;
        if (args.Handled || !HasComp<CovenLeaderComponent>(caster))
            return;

        if (target == caster || TerminatingOrDeleted(target) || !_mobState.IsAlive(caster) ||
            !_mobState.IsAlive(target) || HasComp<MindSwapTrackerComponent>(caster) ||
            HasComp<MindSwapTrackerComponent>(target) ||
            HasComp<VisitingMindComponent>(caster) || HasComp<VisitingMindComponent>(target) ||
            !_minds.TryGetMind(caster, out var casterMind, out var casterMindComp) ||
            casterMindComp.VisitingEntity != null ||
            (HasComp<MindShieldComponent>(target) &&
             (!TryComp<CovenMemberComponent>(caster, out var member) || !member.Has_Necro)))
        {
            _popup.PopupEntity(Loc.GetString("coven-mind-swap-failed"), caster, caster);
            return;
        }

        var targetHasMind = _minds.TryGetMind(target, out var foundMind, out var targetMindComp);
        if ((targetHasMind && targetMindComp!.VisitingEntity != null) || (!targetHasMind && HasComp<ActorComponent>(target)))
        {
            _popup.PopupEntity(Loc.GetString("coven-mind-swap-failed"), caster, caster);
            return;
        }

        EntityUid? targetMind = targetHasMind ? foundMind : null;
        var tracker = EnsureComp<MindSwapTrackerComponent>(caster);
        tracker.Partner = target;
        tracker.OriginalMind = casterMind;
        tracker.PartnerMind = targetMind;
        tracker.TimeRemaining = SwapDuration;
        tracker.IsMaster = true;
        var partnerTracker = EnsureComp<MindSwapTrackerComponent>(target);
        partnerTracker.Partner = caster;
        partnerTracker.IsMaster = false;

        TransferMinds(casterMind, targetMind, caster, target);
        args.Handled = true;
    }

    private void TransferMinds(EntityUid firstMind, EntityUid? secondMind, EntityUid firstBody, EntityUid secondBody)
    {
        _minds.TransferTo(firstMind, null, createGhost: false);
        if (secondMind is { } second)
            _minds.TransferTo(second, null, createGhost: false);
        _minds.TransferTo(firstMind, secondBody);
        if (secondMind is { } partner)
            _minds.TransferTo(partner, firstBody);
    }

    private void OnTrackerShutdown(EntityUid uid, MindSwapTrackerComponent tracker, ref ComponentShutdown args)
    {
        var partnerUid = tracker.Partner;
        tracker.Partner = EntityUid.Invalid;
        if (!TerminatingOrDeleted(partnerUid) &&
            TryComp<MindSwapTrackerComponent>(partnerUid, out var partner) && partner.Partner == uid)
            RemCompDeferred<MindSwapTrackerComponent>(partnerUid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<MindSwapTrackerComponent>();
        while (query.MoveNext(out var body, out var tracker))
        {
            if (!tracker.IsMaster)
                continue;

            tracker.TimeRemaining -= frameTime;
            if (tracker.TimeRemaining > 0)
                continue;

            var partner = tracker.Partner;
            RemCompDeferred<MindSwapTrackerComponent>(body);

            if (TerminatingOrDeleted(body) || TerminatingOrDeleted(partner) ||
                !_minds.TryGetMind(partner, out var currentMind, out var currentMindComp) ||
                currentMind != tracker.OriginalMind || currentMindComp.VisitingEntity != null ||
                HasComp<VisitingMindComponent>(body) || HasComp<VisitingMindComponent>(partner))
                continue;

            var bodyHasMind = _minds.TryGetMind(body, out var bodyMind, out var bodyMindComp);
            if ((tracker.PartnerMind == null && bodyHasMind) ||
                (tracker.PartnerMind == null && HasComp<ActorComponent>(body)) ||
                (tracker.PartnerMind != null && (!bodyHasMind || bodyMind != tracker.PartnerMind ||
                                                  bodyMindComp!.VisitingEntity != null)))
                continue;

            TransferMinds(tracker.OriginalMind, tracker.PartnerMind, partner, body);
        }
    }
}
