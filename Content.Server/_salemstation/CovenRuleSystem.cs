using Content.Server.CovenRule;
using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.CovenNecromancy;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Shared.Chat;
using Content.Shared.CovenMember;
using Content.Shared.CovenEmpowerment;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Zombies;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Roles;
using System.Linq;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.CovenInGameRules;

public sealed class CovenRuleSystem : GameRuleSystem<CovenRuleComponent>
{
    [Dependency] private readonly GameTicker _gameTicker = default!;
    [Dependency] private readonly AntagSelectionSystem _antag = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly Content.Server.Chat.Systems.ChatSystem _chatSystem = default!;
    [Dependency] private readonly Content.Server.Chat.Managers.IChatManager _chatManager = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<RulePlayerJobsAssignedEvent>(OnJobsAssigned, after: new[] { typeof(AntagSelectionSystem) });
        SubscribeLocalEvent<CovenRuleComponent, AfterAntagEntitySelectedEvent>(OnAntagSelected);
    }

    private void OnAntagSelected(Entity<CovenRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        if (HasComp<CovenMemberComponent>(args.EntityUid) && !ent.Comp.ActiveAntags.Contains(args.EntityUid))
            ent.Comp.ActiveAntags.Add(args.EntityUid);
    }

    public bool MakeAdminCoven(ICommonSession session, EntityUid target, ProtoId<AntagPrototype> role)
    {
        if (session.AttachedEntity != target || TerminatingOrDeleted(target) || HasComp<CovenMemberComponent>(target))
        {
            Log.Warning($"Cannot assign Coven role {role} to {ToPrettyString(target)}: target changed or is already a Coven member.");
            return false;
        }

        Entity<AntagSelectionComponent>? rule = null;
        var query = EntityQueryEnumerator<CovenRuleComponent, AntagSelectionComponent>();
        while (query.MoveNext(out var uid, out _, out var selection))
        {
            if (GameTicker.IsGameRuleActive(uid))
            {
                rule = (uid, selection);
                break;
            }
        }

        if (rule == null)
        {
            var uid = _gameTicker.AddGameRule("CovenAdmin");
            var selection = Comp<AntagSelectionComponent>(uid);
            selection.AssignmentComplete = true;
            if (!_gameTicker.StartGameRule(uid))
            {
                Log.Error("Could not start the admin Coven rule.");
                return false;
            }
            rule = (uid, selection);
        }

        var definitions = rule.Value.Comp.Definitions.Where(def => def.PrefRoles.Contains(role)).ToList();
        if (definitions.Count != 1)
        {
            Log.Error($"Expected one Coven definition for {role}, found {definitions.Count}.");
            return false;
        }

        _antag.MakeAntag(rule.Value, session, definitions[0]);
        if (!HasComp<CovenMemberComponent>(target))
        {
            Log.Error($"Failed to assign Coven role {role} to {ToPrettyString(target)}.");
            return false;
        }
        SendCovenBriefing(session);
        return true;
    }

    protected override void Started(EntityUid uid, CovenRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        component.ActiveAntags.Clear();
        component.WeWon = false;
        component.EmpowermentAt = null;
        component.Empowered = null;

        if (!component.EnableVictory || !TryComp<AntagSelectionComponent>(uid, out var selection))
            return;

        var query = EntityQueryEnumerator<CovenRuleComponent, AntagSelectionComponent>();
        while (query.MoveNext(out var otherUid, out var other, out var otherSelection))
        {
            if (otherUid == uid || other.EnableVictory || !GameTicker.IsGameRuleActive(otherUid))
                continue;

            component.ActiveAntags.AddRange(other.ActiveAntags);
            component.EmpowermentAt = other.EmpowermentAt;
            component.Empowered = other.Empowered;
            other.Empowered = null;
            selection.AssignedSessions.UnionWith(otherSelection.AssignedSessions);
            selection.AssignedMinds.AddRange(otherSelection.AssignedMinds);
            _gameTicker.EndGameRule(otherUid);
        }
    }

    private void OnJobsAssigned(RulePlayerJobsAssignedEvent args)
    {
        var query = EntityQueryEnumerator<CovenRuleComponent, AntagSelectionComponent>();
        while (query.MoveNext(out var uid, out var rule, out var selection))
        {
            if (!GameTicker.IsGameRuleActive(uid))
                continue;

            foreach (var session in selection.AssignedSessions)
            {
                if (session.AttachedEntity is { } mob && HasComp<CovenMemberComponent>(mob))
                {
                    if (!rule.ActiveAntags.Contains(mob))
                        rule.ActiveAntags.Add(mob);
                }
            }

            SendCovenBriefing(rule);
        }
    }

    protected override void Ended(EntityUid uid, CovenRuleComponent component, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        component.WeWon = false;
        if (component.Empowered is { } empowered && !TerminatingOrDeleted(empowered))
            RemComp<CovenEmpoweredComponent>(empowered);
        component.Empowered = null;
        component.EmpowermentAt = null;
        component.ActiveAntags.Clear();
    }

    protected override void ActiveTick(EntityUid uid, CovenRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        if (component.EmpowermentAt == null)
        {
            if (GameTicker.RunLevel != GameRunLevel.InRound)
                return;
            component.EmpowermentAt = GameTicker.RoundStartTimeSpan + TimeSpan.FromMinutes(10);
        }

        if (Timing.CurTime < component.EmpowermentAt)
            return;

        if (component.Empowered is { } current &&
            !TerminatingOrDeleted(current) &&
            HasComp<CovenMemberComponent>(current) &&
            HasComp<CovenEmpoweredComponent>(current) &&
            !_mobState.IsDead(current))
            return;

        if (component.Empowered is { } old && !TerminatingOrDeleted(old))
            RemComp<CovenEmpoweredComponent>(old);
        component.Empowered = null;

        var candidates = new List<EntityUid>();
        var members = EntityQueryEnumerator<CovenMemberComponent, MobStateComponent>();
        while (members.MoveNext(out var member, out _, out _))
        {
            if (!TerminatingOrDeleted(member) && !_mobState.IsDead(member))
                candidates.Add(member);
        }
        if (candidates.Count == 0)
            return;

        var selected = RobustRandom.Pick(candidates);
        component.Empowered = selected;
        EnsureComp<CovenEmpoweredComponent>(selected);
        AnnounceEmpowerment(uid, selected);
    }

    private void AnnounceEmpowerment(EntityUid rule, EntityUid selected)
    {
        var message = Loc.GetString("coven-necronomicon-radio", ("name", MetaData(selected).EntityName));
        var wrapped = $"[radiochannel=\"Coven\"]\\[{Loc.GetString("chat-radio-coven")}\\] {FormattedMessage.EscapeText(message)}[/radiochannel]";
        var recipients = new HashSet<ICommonSession>();
        if (TryComp<AntagSelectionComponent>(rule, out var selection))
        {
            foreach (var session in selection.AssignedSessions)
            {
                if (session.AttachedEntity is { } attached &&
                    (HasComp<CovenMemberComponent>(attached) || HasComp<GhostComponent>(attached)))
                    recipients.Add(session);
            }
        }
        var members = EntityQueryEnumerator<CovenMemberComponent, ActorComponent>();
        while (members.MoveNext(out _, out _, out var actor))
        {
            if (actor.PlayerSession != null)
                recipients.Add(actor.PlayerSession);
        }

        foreach (var recipient in recipients)
            _chatManager.ChatMessageToOne(ChatChannel.Radio, message, wrapped, selected, false, recipient.Channel);
    }

    protected override void AppendRoundEndText(EntityUid uid, CovenRuleComponent component, GameRuleComponent gameRule, ref RoundEndTextAppendEvent args)
    {
        base.AppendRoundEndText(uid, component, gameRule, ref args);

        if (!component.EnableVictory && component.ActiveAntags.Count == 0)
            return;

        if (component.WeWon)
            args.AddLine("The Coven wins!");

        var covenMembers = component.ActiveAntags
            .Where(member => HasComp<CovenMemberComponent>(member))
            .Distinct()
            .ToList();

        if (covenMembers.Count == 0)
        {
            args.AddLine("Coven members: none");
            return;
        }

        args.AddLine("Coven members:");
        foreach (var member in covenMembers)
        {
            var sessionName = string.Empty;
            if (TryComp<ActorComponent>(member, out var actor) && actor.PlayerSession != null)
                sessionName = actor.PlayerSession.Name;

            var entityName = MetaData(member).EntityName;
            args.AddLine($"- {entityName} ({sessionName})");
        }
    }

    private void OnMobStateChanged(MobStateChangedEvent ev)
    {
        if (ev.NewMobState != MobState.Dead)
            return;

        var query = EntityQueryEnumerator<CovenRuleComponent>();
        while (query.MoveNext(out var uid, out var rule))
        {
            if (!GameTicker.IsGameRuleActive(uid))
                continue;

            CheckWinCondition(uid, rule);
        }
    }

    private void CheckWinCondition(EntityUid ruleUid, CovenRuleComponent rule)
    {
        if (!rule.EnableVictory || rule.WeWon)
            return;

        var livingNonCovenPlayerFound = false;
        var mindQuery = EntityQueryEnumerator<MindComponent>();
        while (mindQuery.MoveNext(out var mindUid, out var mind))
        {
            if (mind.OwnedEntity == null)
                continue;

            var playerMob = mind.OwnedEntity.Value;
            if (_mobState.IsDead(playerMob))
                continue;

            if (HasComp<CovenMemberComponent>(playerMob))
                continue;

            if (HasComp<ZombieComponent>(playerMob) && HasComp<CovenZombieComponent>(playerMob))
                continue;

            livingNonCovenPlayerFound = true;
            break;
        }

        if (!livingNonCovenPlayerFound)
            TriggerFactionVictory(ruleUid, rule);
    }

    private void TriggerFactionVictory(EntityUid ruleUid, CovenRuleComponent rule)
    {
        rule.WeWon = true;

        _chatSystem.DispatchStationAnnouncement(
            ruleUid,
            "The station has fallen to sorcery and witchcraft. The Coven wins!",
            sender: "Central Command Warning"
        );

        _gameTicker.EndRound();
    }

    private void SendCovenBriefing(CovenRuleComponent component)
    {
        foreach (var mob in component.ActiveAntags)
        {
            if (TryComp<ActorComponent>(mob, out var actor) && actor.PlayerSession != null)
                SendCovenBriefing(actor.PlayerSession);
        }
    }

    private void SendCovenBriefing(ICommonSession session)
    {
        var message = "[color=purple][bold]You are part of the Coven!:[/bold]\n" +
                      "Your circle sent you to wipe out this station's crew with deception and witchcraft.\n" +
                      "Avenge your fallen brothers and sisters!\n" +
                      "Use :k to speak on the Coven radio channel. After ten minutes, the Necronomicon empowers one living Coven member; on death it passes to another.\n" +
                      "Empowered Leaders can smite, Hex Masters cause explosions, Necromancers speed up Coven zombies, and Illusionists can forge broadcasts.[/color]";

        _chatManager.ChatMessageToOne(
                ChatChannel.Server,
                message,
                string.Empty,
                EntityUid.Invalid,
                false,
                session.Channel
            );
    }
}
