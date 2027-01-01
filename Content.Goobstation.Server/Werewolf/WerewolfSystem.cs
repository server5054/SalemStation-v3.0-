// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared.Werewolf;
using Content.Goobstation.Shared.Werewolf.Components;
using Content.Goobstation.Shared.Werewolf.Systems;
using Content.Server._EinsteinEngines.Language;
using Content.Server.Administration.Logs;
using Content.Server.Polymorph.Systems;
using Content.Shared._EinsteinEngines.Forensics;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language.Events;
using Content.Shared._Shitmed.Damage;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Actions;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server.Werewolf;

/// <summary>
/// Handles werewolves: transforming between the humanoid and wolf forms, their resilience to death,
/// converted werewolves' involuntary transformations and the wolf form's abilities.
/// </summary>
public sealed partial class WerewolfSystem : SharedWerewolfSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private PolymorphSystem _polymorph = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _role = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    public static readonly ProtoId<LanguagePrototype> WolfLanguage = "Dog";

    /// <summary>
    /// Retry delay for involuntary transformations that could not happen (e.g. while handcuffed).
    /// </summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WerewolfComponent, MapInitEvent>(OnHumanoidMapInit);
        SubscribeLocalEvent<WerewolfComponent, ComponentShutdown>(OnHumanoidShutdown);
        SubscribeLocalEvent<WerewolfComponent, WerewolfTransformEvent>(OnTransformAction);
        SubscribeLocalEvent<WerewolfComponent, WerewolfTransformDoAfterEvent>(OnTransformDoAfter);
        SubscribeLocalEvent<WerewolfComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<WerewolfComponent, UpdateMobStateEvent>(OnHumanoidUpdateMobState,
            after: [typeof(MobThresholdSystem)]);
        SubscribeLocalEvent<WerewolfComponent, MobStateChangedEvent>(OnHumanoidMobStateChanged);
        SubscribeLocalEvent<WerewolfComponent, CuffedStateChangeEvent>(OnCuffedStateChange);

        SubscribeLocalEvent<WerewolfFormComponent, ComponentShutdown>(OnFormShutdown);
        SubscribeLocalEvent<WerewolfFormComponent, WerewolfRevertEvent>(OnRevertAction);
        SubscribeLocalEvent<WerewolfFormComponent, WerewolfRevertDoAfterEvent>(OnRevertDoAfter);
        SubscribeLocalEvent<WerewolfFormComponent, UpdateMobStateEvent>(OnFormUpdateMobState,
            after: [typeof(MobThresholdSystem)]);
        SubscribeLocalEvent<WerewolfFormComponent, MobStateChangedEvent>(OnFormMobStateChanged);
        SubscribeLocalEvent<WerewolfFormComponent, CuffedStateChangeEvent>(OnFormCuffedStateChange);
        SubscribeLocalEvent<WerewolfFormComponent, DetermineEntityLanguagesEvent>(OnDetermineLanguages);

        InitializeAbilities();
        InitializeWolfsbane();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        // Paused humanoid bodies (while the wolf form exists) are skipped by this query.
        var humanoids = EntityQueryEnumerator<WerewolfComponent>();
        while (humanoids.MoveNext(out var uid, out var comp))
        {
            if (comp.RejectDeath)
            {
                comp.RejectDeath = false;
                RejectDeath(uid);
            }

            if (now >= comp.NextRegen)
            {
                comp.NextRegen = now + comp.RegenInterval;
                TryRegenerate(uid, comp);
            }

            if (comp.WolfForm != null || _mobState.IsDead(uid))
                continue;

            if (comp.FirstTransformAt is { } first)
            {
                if (now < first)
                    continue;

                comp.FirstTransformAt = null;
                if (TransformToWolf((uid, comp), comp.FirstTransformDuration, null) == null)
                {
                    comp.FirstTransformAt = now + RetryDelay;
                    continue;
                }

                comp.NextRandomTransform = now + RandomInterval(comp);
                continue;
            }

            if (comp.Converted && comp.NextRandomTransform is { } next && now >= next)
            {
                var duration = _random.Next(comp.RandomTransformDurationMin, comp.RandomTransformDurationMax);
                comp.NextRandomTransform = TransformToWolf((uid, comp), duration, duration) == null
                    ? now + RetryDelay
                    : now + RandomInterval(comp);
            }
        }

        var forms = EntityQueryEnumerator<WerewolfFormComponent>();
        while (forms.MoveNext(out var uid, out var form))
        {
            if (form.RejectDeath)
            {
                form.RejectDeath = false;
                RejectDeath(uid);
            }

            if (now >= form.NextRegen)
            {
                form.NextRegen = now + TimeSpan.FromSeconds(1);
                if (form.Humanoid is { } humanoid && TryComp<WerewolfComponent>(humanoid, out var comp))
                {
                    form.NextRegen = now + comp.RegenInterval;
                    TryRegenerate(uid, comp);
                }
            }

            if (form.AutoRevertAt is not { } revertAt || now < revertAt)
                continue;

            if (IsCuffed(uid))
            {
                form.AutoRevertAt = now + RetryDelay;
                continue;
            }

            form.AutoRevertAt = null;
            _popup.PopupEntity(Loc.GetString("werewolf-random-revert"), uid, uid, PopupType.Medium);
            Revert((uid, form));
        }
    }

    private TimeSpan RandomInterval(WerewolfComponent comp)
    {
        return _random.Next(comp.RandomTransformIntervalMin, comp.RandomTransformIntervalMax);
    }

    #region Humanoid form

    private void OnHumanoidMapInit(Entity<WerewolfComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextRegen = _timing.CurTime + ent.Comp.RegenInterval;

        if (!HasComp<ScentTrackerComponent>(ent))
        {
            AddComp<ScentTrackerComponent>(ent);
            ent.Comp.AddedScentTracker = true;
        }

        // Converted werewolves only learn to transform at will after their first transformation.
        if (ent.Comp.FirstTransformAt == null)
            EnsureTransformAction(ent);

        Dirty(ent);
    }

    private void OnHumanoidShutdown(Entity<WerewolfComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.TransformActionEntity);

        if (ent.Comp.AddedScentTracker && !TerminatingOrDeleted(ent))
            RemComp<ScentTrackerComponent>(ent);
    }

    private void EnsureTransformAction(Entity<WerewolfComponent> ent)
    {
        if (ent.Comp.TransformActionEntity != null && Exists(ent.Comp.TransformActionEntity))
            return;

        _actions.AddAction(ent, ref ent.Comp.TransformActionEntity, ent.Comp.TransformAction);
        Dirty(ent);
    }

    private void OnTransformAction(Entity<WerewolfComponent> ent, ref WerewolfTransformEvent args)
    {
        if (args.Handled)
            return;

        if (!CanTransform(ent, ent.Owner, true))
            return;

        var doAfter = new DoAfterArgs(EntityManager, ent, ent.Comp.TransformDelay, new WerewolfTransformDoAfterEvent(), ent)
        {
            BreakOnMove = false,
            BreakOnDamage = false,
            NeedHand = false,
            RequireCanInteract = false,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupEntity(Loc.GetString("werewolf-transform-start", ("user", ent.Owner)), ent, PopupType.MediumCaution);
        // The cooldown is started by the new form, so don't mark the action handled here.
    }

    private void OnTransformDoAfter(Entity<WerewolfComponent> ent, ref WerewolfTransformDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (!CanTransform(ent, ent.Owner, true))
            return;

        if (TryComp<HungerComponent>(ent, out var hunger))
            _hunger.ModifyHunger(ent, -GetTransformHungerCost(ent.Comp, hunger), hunger);

        TransformToWolf(ent, null, null);
    }

    private float GetTransformHungerCost(WerewolfComponent comp, HungerComponent hunger)
    {
        return hunger.Thresholds[HungerThreshold.Overfed] * comp.TransformHungerCost;
    }

    private bool CanTransform(Entity<WerewolfComponent> ent, EntityUid user, bool voluntary)
    {
        if (ent.Comp.WolfForm != null)
            return false;

        if (IsCuffed(ent))
        {
            _popup.PopupEntity(Loc.GetString("werewolf-transform-cuffed"), user, user);
            return false;
        }

        if (!voluntary)
            return true;

        if (TryComp<HungerComponent>(ent, out var hunger)
            && _hunger.GetHunger(hunger) < GetTransformHungerCost(ent.Comp, hunger))
        {
            _popup.PopupEntity(Loc.GetString("werewolf-transform-hungry"), user, user);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Turns a werewolf's humanoid body into the wolf form.
    /// </summary>
    /// <param name="lockFor">If set, the wolf form can't be left voluntarily for this long.</param>
    /// <param name="autoRevertAfter">If set, the wolf form reverts automatically after this long.</param>
    /// <returns>The wolf form, or null if the transformation failed.</returns>
    public EntityUid? TransformToWolf(Entity<WerewolfComponent> ent, TimeSpan? lockFor, TimeSpan? autoRevertAfter)
    {
        if (ent.Comp.WolfForm != null || IsCuffed(ent))
            return null;

        if (_polymorph.PolymorphEntity(ent, ent.Comp.Polymorph) is not { } wolf)
            return null;

        // OnPolymorphed has set up the form by now.
        if (TryComp<WerewolfFormComponent>(wolf, out var form))
        {
            var now = _timing.CurTime;
            if (lockFor != null)
                form.LockedUntil = now + lockFor.Value;
            if (autoRevertAfter != null)
                form.AutoRevertAt = now + autoRevertAfter.Value;

            var revertCooldown = TimeSpan.FromTicks(Math.Max(ent.Comp.TransformCooldown.Ticks, (lockFor ?? TimeSpan.Zero).Ticks));
            _actions.SetCooldown(form.RevertActionEntity, revertCooldown);
            Dirty(wolf, form);
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):player} transformed into a werewolf ({ToPrettyString(wolf):entity})");
        return wolf;
    }

    private void OnPolymorphed(Entity<WerewolfComponent> ent, ref PolymorphedEvent args)
    {
        if (!args.IsRevert)
        {
            var wolf = args.NewEntity;
            ent.Comp.WolfForm = wolf;
            Dirty(ent);

            var form = EnsureComp<WerewolfFormComponent>(wolf);
            form.Humanoid = ent;
            form.NextRegen = _timing.CurTime + ent.Comp.RegenInterval;
            CopyColors(ent, form);

            foreach (var proto in form.Actions)
            {
                EntityUid? action = null;
                if (!_actions.AddAction(wolf, ref action, proto) || action == null)
                    continue;

                form.ActionEntities.Add(action.Value);
                if (proto == "ActionWerewolfRevert")
                    form.RevertActionEntity = action;
            }

            if (!ent.Comp.Converted && ent.Comp.CursesRemaining > 0)
            {
                _actions.AddAction(wolf, ref form.CurseActionEntity, form.CurseAction);
                if (form.CurseActionEntity is { } curse)
                    form.ActionEntities.Add(curse);
            }

            Dirty(wolf, form);

            SyncNutrition(ent, wolf);
            _language.UpdateEntityLanguages(wolf);
            return;
        }

        // Reverted back into the humanoid body.
        ent.Comp.WolfForm = null;
        SyncNutrition(args.OldEntity, ent);
        EnsureTransformAction(ent);
        _actions.SetCooldown(ent.Comp.TransformActionEntity, ent.Comp.TransformCooldown);
        Dirty(ent);
    }

    /// <summary>
    /// Gives the wolf form the humanoid's hair and eye colors. Bald people keep the default fur color.
    /// </summary>
    private void CopyColors(EntityUid humanoid, WerewolfFormComponent form)
    {
        if (!TryComp<HumanoidAppearanceComponent>(humanoid, out var appearance))
            return;

        form.EyeColor = appearance.EyeColor.WithAlpha(1f);

        if (appearance.MarkingSet.TryGetCategory(MarkingCategories.Hair, out var hair)
            && hair.FirstOrDefault(m => m.MarkingId != HairStyles.DefaultHairStyle) is { } style
            && style.MarkingColors.Count > 0)
            form.FurColor = style.MarkingColors[0].WithAlpha(1f);
    }

    /// <summary>
    /// Copies hunger and thirst between forms, since polymorphs don't keep them.
    /// </summary>
    private void SyncNutrition(EntityUid from, EntityUid to)
    {
        if (TryComp<HungerComponent>(from, out var fromHunger) && TryComp<HungerComponent>(to, out var toHunger))
            _hunger.SetHunger(to, _hunger.GetHunger(fromHunger), toHunger);

        if (TryComp<ThirstComponent>(from, out var fromThirst) && TryComp<ThirstComponent>(to, out var toThirst))
            _thirst.SetThirst(to, toThirst, fromThirst.CurrentThirst);
    }

    #endregion

    #region Wolf form

    private void OnFormShutdown(Entity<WerewolfFormComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Humanoid is { } humanoid
            && TryComp<WerewolfComponent>(humanoid, out var comp)
            && comp.WolfForm == ent.Owner)
        {
            comp.WolfForm = null;
            Dirty(humanoid, comp);
        }
    }

    private void OnRevertAction(Entity<WerewolfFormComponent> ent, ref WerewolfRevertEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.LockedUntil is { } locked && _timing.CurTime < locked)
        {
            _popup.PopupEntity(Loc.GetString("werewolf-revert-locked"), ent, ent);
            return;
        }

        if (IsCuffed(ent))
        {
            _popup.PopupEntity(Loc.GetString("werewolf-transform-cuffed"), ent, ent);
            return;
        }

        var humanoid = ent.Comp.Humanoid;
        var delay = humanoid != null && TryComp<WerewolfComponent>(humanoid, out var comp)
            ? comp.TransformDelay
            : TimeSpan.FromSeconds(3);

        var doAfter = new DoAfterArgs(EntityManager, ent, delay, new WerewolfRevertDoAfterEvent(), ent)
        {
            BreakOnMove = false,
            BreakOnDamage = false,
            NeedHand = false,
            RequireCanInteract = false,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString("werewolf-revert-start", ("user", ent.Owner)), ent, PopupType.Medium);
    }

    private void OnRevertDoAfter(Entity<WerewolfFormComponent> ent, ref WerewolfRevertDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (IsCuffed(ent))
            return;

        // Turning back drains all of the wolf's hunger.
        if (TryComp<HungerComponent>(ent, out var hunger))
            _hunger.SetHunger(ent, hunger.Thresholds[HungerThreshold.Dead], hunger);

        Revert(ent);
    }

    /// <summary>
    /// Turns the wolf form back into its humanoid body.
    /// </summary>
    public EntityUid? Revert(Entity<WerewolfFormComponent> ent)
    {
        var humanoid = _polymorph.Revert(ent.Owner);
        if (humanoid != null)
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(humanoid.Value):player} reverted from werewolf form");

        return humanoid;
    }

    private void OnDetermineLanguages(Entity<WerewolfFormComponent> ent, ref DetermineEntityLanguagesEvent args)
    {
        // The beast can only bark and growl, but still understands what it used to.
        args.SpokenLanguages.Clear();
        args.SpokenLanguages.Add(WolfLanguage);
        args.UnderstoodLanguages.Add(WolfLanguage);
    }

    #endregion

    #region Death and regeneration

    private void OnHumanoidUpdateMobState(Entity<WerewolfComponent> ent, ref UpdateMobStateEvent args)
    {
        PreventDeath(ent, ref args);
    }

    private void OnFormUpdateMobState(Entity<WerewolfFormComponent> ent, ref UpdateMobStateEvent args)
    {
        PreventDeath(ent, ref args);
    }

    /// <summary>
    /// Werewolves can't die unless restrained with silver: they stay critical instead.
    /// </summary>
    private void PreventDeath(EntityUid uid, ref UpdateMobStateEvent args)
    {
        // Someone who already died in silver stays dead once the silver comes off.
        if (args.State != MobState.Dead
            || args.Component.CurrentState == MobState.Dead
            || IsSilverRestrained(uid))
            return;

        if (_mobState.HasState(uid, MobState.Critical, args.Component))
            args.State = MobState.Critical;
    }

    private void OnHumanoidMobStateChanged(Entity<WerewolfComponent> ent, ref MobStateChangedEvent args)
    {
        ent.Comp.RejectDeath = args.NewMobState == MobState.Dead && !IsSilverRestrained(ent);
    }

    private void OnFormMobStateChanged(Entity<WerewolfFormComponent> ent, ref MobStateChangedEvent args)
    {
        ent.Comp.RejectDeath = args.NewMobState == MobState.Dead && !IsSilverRestrained(ent);
    }

    /// <summary>
    /// Some things (succumbing, suicide, instant kills) set the dead state directly, bypassing <see cref="PreventDeath"/>.
    /// Brings the werewolf back to crit, from where they regenerate.
    /// </summary>
    private void RejectDeath(EntityUid uid)
    {
        if (_mobState.IsDead(uid) && _mobState.HasState(uid, MobState.Critical))
            _mobState.ChangeMobState(uid, MobState.Critical);
    }

    private void OnCuffedStateChange(Entity<WerewolfComponent> ent, ref CuffedStateChangeEvent args)
    {
        _mobState.UpdateMobState(ent);
    }

    private void OnFormCuffedStateChange(Entity<WerewolfFormComponent> ent, ref CuffedStateChangeEvent args)
    {
        _mobState.UpdateMobState(ent);
    }

    private void TryRegenerate(EntityUid uid, WerewolfComponent comp)
    {
        if (!_mobState.IsCritical(uid) || IsSilverRestrained(uid))
            return;

        // Same way zombies heal.
        _damageable.ChangeDamage(uid,
            comp.CritRegen,
            true,
            false,
            ignoreBlockers: true,
            targetPart: TargetBodyPart.All,
            splitDamage: SplitDamageBehavior.SplitEnsureAll,
            canMiss: false);
    }

    #endregion

    #region Helpers

    public bool IsCuffed(EntityUid uid)
    {
        return TryComp<CuffableComponent>(uid, out var cuffable) && _cuffable.IsCuffed((uid, cuffable), false);
    }

    public bool IsSilverRestrained(EntityUid uid)
    {
        return TryComp<CuffableComponent>(uid, out var cuffable)
               && _cuffable.GetAllCuffs((uid, cuffable)).Any(HasComp<SilverRestraintComponent>);
    }

    /// <summary>
    /// Gets the humanoid body of a werewolf in either form.
    /// </summary>
    public Entity<WerewolfComponent>? GetHumanoid(EntityUid uid)
    {
        if (TryComp<WerewolfComponent>(uid, out var comp))
            return (uid, comp);

        if (TryComp<WerewolfFormComponent>(uid, out var form)
            && form.Humanoid is { } humanoid
            && TryComp(humanoid, out comp))
            return (humanoid, comp);

        return null;
    }

    #endregion
}
