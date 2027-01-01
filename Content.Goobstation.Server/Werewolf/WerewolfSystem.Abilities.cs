// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Goobstation.Shared.Werewolf;
using Content.Goobstation.Shared.Werewolf.Components;
using Content.Goobstation.Shared.Werewolf.Roles;
using Content.Server.Antag;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Containers;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server.Werewolf;

public sealed partial class WerewolfSystem
{
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    public static readonly EntProtoId ConvertedMindRole = "WerewolfConvertedMindRole";

    private void InitializeAbilities()
    {
        SubscribeLocalEvent<WerewolfFormComponent, WerewolfPounceEvent>(OnPounce);
        SubscribeLocalEvent<WerewolfFormComponent, WerewolfTossEvent>(OnToss);
        SubscribeLocalEvent<WerewolfFormComponent, WerewolfThrashEvent>(OnThrash);
        SubscribeLocalEvent<WerewolfFormComponent, WerewolfHowlEvent>(OnHowl);
        SubscribeLocalEvent<WerewolfFormComponent, WerewolfBestowCurseEvent>(OnBestowCurse);
        SubscribeLocalEvent<WerewolfFormComponent, WerewolfCurseDoAfterEvent>(OnCurseDoAfter);
        SubscribeLocalEvent<WerewolfFormComponent, IngestingEvent>(OnIngesting);
    }

    #region Pounce

    private void OnPounce(Entity<WerewolfFormComponent> ent, ref WerewolfPounceEvent args)
    {
        if (args.Handled)
            return;

        var userPos = _xform.GetMapCoordinates(ent);
        var targetPos = _xform.ToMapCoordinates(args.Target);
        if (userPos.MapId != targetPos.MapId)
            return;

        var direction = targetPos.Position - userPos.Position;
        if (direction.LengthSquared() < 0.01f)
            return;

        if (direction.Length() > ent.Comp.PounceRange)
            direction = Vector2.Normalize(direction) * ent.Comp.PounceRange;

        args.Handled = true;
        _throwing.TryThrow(ent, direction, ent.Comp.PounceSpeed, null, 0f, compensateFriction: true, recoil: false, playSound: false, doSpin: false);
        _popup.PopupEntity(Loc.GetString("werewolf-pounce", ("user", ent.Owner)), ent, PopupType.MediumCaution);
    }

    #endregion

    #region Toss

    private void OnToss(Entity<WerewolfFormComponent> ent, ref WerewolfTossEvent args)
    {
        if (args.Handled || args.Target == ent.Owner)
            return;

        var target = args.Target;
        if (!CanBeFlung(target))
        {
            _popup.PopupEntity(Loc.GetString("werewolf-toss-fail", ("target", target)), ent, ent);
            return;
        }

        var direction = AwayFrom(ent, target);
        args.Handled = true;

        _throwing.TryThrow(target, direction * ent.Comp.TossDistance, ent.Comp.TossSpeed, ent, 0f, compensateFriction: true);
        _popup.PopupEntity(Loc.GetString("werewolf-toss", ("user", ent.Owner), ("target", target)), ent, PopupType.MediumCaution);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):player} tossed {ToPrettyString(target):target} as a werewolf");
    }

    #endregion

    #region Thrash

    private void OnThrash(Entity<WerewolfFormComponent> ent, ref WerewolfThrashEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        ThrashOutOfRestraints(ent);

        if (TryComp<MeleeWeaponComponent>(ent, out var melee))
        {
            // Without the flags this would also hit everything inside of creatures: each of their (and our own)
            // body parts, organs and items, dealing the damage many times over.
            foreach (var target in _lookup.GetEntitiesInRange(ent, ent.Comp.ThrashRange, LookupFlags.Uncontained))
            {
                if (target == ent.Owner
                    || !HasComp<DamageableComponent>(target)
                    || _container.IsEntityInContainer(target))
                    continue;

                _damageable.TryChangeDamage(target, melee.Damage, origin: ent);

                if (HasComp<MobStateComponent>(target))
                    _stun.TryKnockdown(target, ent.Comp.ThrashKnockdown, true);
            }
        }

        _audio.PlayPvs(ent.Comp.ThrashSound, ent);
        _popup.PopupEntity(Loc.GetString("werewolf-thrash", ("user", ent.Owner)), ent, PopupType.MediumCaution);
    }

    /// <summary>
    /// Drops every pair of cuffs on the werewolf, except for silver restraints.
    /// </summary>
    private void ThrashOutOfRestraints(Entity<WerewolfFormComponent> ent)
    {
        if (!TryComp<CuffableComponent>(ent, out var cuffable))
            return;

        foreach (var cuff in _cuffable.GetAllCuffs((ent, cuffable)).ToList())
        {
            // No user, so the cuffs fall to the floor instead of ending up in the werewolf's hands.
            if (!HasComp<SilverRestraintComponent>(cuff))
                _cuffable.Uncuff(ent, null, cuff, cuffable);
        }
    }

    #endregion

    #region Howl

    private void OnHowl(Entity<WerewolfFormComponent> ent, ref WerewolfHowlEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        foreach (var target in _lookup.GetEntitiesInRange(ent, ent.Comp.HowlRange, LookupFlags.Uncontained))
        {
            if (target == ent.Owner || !CanBeFlung(target))
                continue;

            var direction = AwayFrom(ent, target);
            _throwing.TryThrow(target, direction * ent.Comp.HowlDistance, ent.Comp.HowlSpeed, ent, 0f, compensateFriction: true);
        }

        _audio.PlayPvs(ent.Comp.HowlSound, ent);
        _popup.PopupEntity(Loc.GetString("werewolf-howl", ("user", ent.Owner)), ent, PopupType.LargeCaution);
    }

    #endregion

    #region Bestow curse

    private void OnBestowCurse(Entity<WerewolfFormComponent> ent, ref WerewolfBestowCurseEvent args)
    {
        if (args.Handled)
            return;

        if (!CanCurse(ent, args.Target, true))
            return;

        var doAfter = new DoAfterArgs(EntityManager, ent, ent.Comp.CurseDelay, new WerewolfCurseDoAfterEvent(), ent, args.Target)
        {
            BreakOnMove = true,
            BreakOnDamage = false,
            NeedHand = false,
            DistanceThreshold = 1.5f,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        // The cooldown only starts once the curse is actually bestowed.
        _popup.PopupEntity(Loc.GetString("werewolf-curse-start", ("user", ent.Owner), ("target", args.Target)), ent, PopupType.LargeCaution);
    }

    private bool CanCurse(Entity<WerewolfFormComponent> ent, EntityUid target, bool popup)
    {
        if (GetHumanoid(ent) is not { } humanoid || humanoid.Comp.Converted)
            return false;

        if (humanoid.Comp.CursesRemaining <= 0)
        {
            if (popup)
                _popup.PopupEntity(Loc.GetString("werewolf-curse-none-left"), ent, ent);
            return false;
        }

        if (target == ent.Owner
            || !HasComp<HumanoidAppearanceComponent>(target)
            || HasComp<LycanthropyImmuneComponent>(target)
            || !_mind.TryGetMind(target, out _, out _)
            || _mobState.IsDead(target))
        {
            if (popup)
                _popup.PopupEntity(Loc.GetString("werewolf-curse-invalid", ("target", target)), ent, ent);
            return false;
        }

        if (IsWerewolf(target))
        {
            if (popup)
                _popup.PopupEntity(Loc.GetString("werewolf-curse-already", ("target", target)), ent, ent);
            return false;
        }

        return true;
    }

    private void OnCurseDoAfter(Entity<WerewolfFormComponent> ent, ref WerewolfCurseDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;

        if (!CanCurse(ent, target, true) || GetHumanoid(ent) is not { } humanoid)
            return;

        Curse(target);

        humanoid.Comp.CursesRemaining--;
        Dirty(humanoid);

        if (humanoid.Comp.CursesRemaining <= 0)
        {
            _actions.RemoveAction(ent.Owner, ent.Comp.CurseActionEntity);
            ent.Comp.CurseActionEntity = null;
        }
        else
        {
            _actions.StartUseDelay(ent.Comp.CurseActionEntity);
        }

        if (_mind.TryGetMind(ent, out var mindId, out _)
            && _role.MindHasRole<WerewolfRoleComponent>(mindId, out var role))
        {
            role.Value.Comp2.PackSize++;
        }

        _popup.PopupEntity(Loc.GetString("werewolf-curse-success", ("target", target)), ent, ent, PopupType.Large);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(ent):player} bestowed the werewolf curse on {ToPrettyString(target):target}");
    }

    /// <summary>
    /// Curses someone with lycanthropy, making them a converted werewolf.
    /// They transform for the first time after a short delay.
    /// </summary>
    public bool Curse(EntityUid target)
    {
        if (IsWerewolf(target) || HasComp<LycanthropyImmuneComponent>(target))
            return false;

        var comp = Factory.GetComponent<WerewolfComponent>();
        comp.Converted = true;
        comp.CursesRemaining = 0;
        comp.FirstTransformAt = _timing.CurTime + comp.FirstTransformDelay;
        AddComp(target, comp);

        if (_mind.TryGetMind(target, out var mindId, out var mind))
        {
            _role.MindAddRole(mindId, ConvertedMindRole, mind, true);
            _antag.SendBriefing(target, Loc.GetString("werewolf-converted-briefing"), Color.DarkRed, null);
        }

        return true;
    }

    #endregion

    #region Eating

    private void OnIngesting(Entity<WerewolfFormComponent> ent, ref IngestingEvent args)
    {
        // Only solid food heals, not drinks.
        if (!TryComp<EdibleComponent>(args.Food, out var edible) || edible.Solution != "food")
            return;

        _damageable.TryChangeDamage(ent.Owner, ent.Comp.EatHeal, true, false, canMiss: false);
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Whether something can be thrown around by werewolf abilities.
    /// </summary>
    private bool CanBeFlung(EntityUid target)
    {
        if (!TryComp<PhysicsComponent>(target, out var physics) || physics.BodyType == BodyType.Static)
            return false;

        var xform = Transform(target);
        return !xform.Anchored && !_container.IsEntityInContainer(target);
    }

    /// <summary>
    /// Unit vector pointing from <paramref name="from"/> to <paramref name="target"/>.
    /// </summary>
    private Vector2 AwayFrom(EntityUid from, EntityUid target)
    {
        var direction = _xform.GetWorldPosition(target) - _xform.GetWorldPosition(from);
        if (direction.LengthSquared() < 0.01f)
            direction = _xform.GetWorldRotation(from).ToWorldVec();

        return Vector2.Normalize(direction);
    }

    #endregion
}
