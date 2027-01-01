// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Werewolf;
using Content.Goobstation.Shared.Werewolf.Components;
using Content.Goobstation.Shared.Werewolf.Roles;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;

namespace Content.Goobstation.Server.Werewolf;

public sealed partial class WerewolfSystem
{
    private void InitializeWolfsbane()
    {
        SubscribeLocalEvent<WolfsbaneComponent, AfterInteractEvent>(OnWolfsbaneInteract,
            before: [typeof(IngestionSystem)]); // it is edible produce, but cure werewolves instead of feeding them
        SubscribeLocalEvent<WolfsbaneComponent, WolfsbaneCureDoAfterEvent>(OnWolfsbaneDoAfter);
    }

    private void OnWolfsbaneInteract(Entity<WolfsbaneComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (!IsWerewolf(target))
            return;

        args.Handled = true;

        if (GetHumanoid(target) is not { } humanoid || !humanoid.Comp.Converted)
        {
            _popup.PopupEntity(Loc.GetString("wolfsbane-no-effect", ("target", target)), args.User, args.User);
            return;
        }

        if (_mobState.IsDead(target))
        {
            _popup.PopupEntity(Loc.GetString("wolfsbane-dead", ("target", target)), args.User, args.User);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.CureDelay, new WolfsbaneCureDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = 1.5f,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupEntity(Loc.GetString("wolfsbane-start", ("user", args.User), ("target", target)), target, PopupType.MediumCaution);
    }

    private void OnWolfsbaneDoAfter(Entity<WolfsbaneComponent> ent, ref WolfsbaneCureDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;

        if (_mobState.IsDead(target))
            return;

        if (!Cure(target))
            return;

        _popup.PopupEntity(Loc.GetString("wolfsbane-cured"), args.User, args.User, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(args.User):player} cured {ToPrettyString(target):target} of lycanthropy with wolfsbane");

        if (ent.Comp.Consumed)
            QueueDel(ent);
    }

    /// <summary>
    /// Cures a converted werewolf, reverting them if transformed. Original werewolves can't be cured.
    /// </summary>
    public bool Cure(EntityUid target)
    {
        if (GetHumanoid(target) is not { } humanoid || !humanoid.Comp.Converted)
            return false;

        if (humanoid.Comp.WolfForm is { } wolf && TryComp<WerewolfFormComponent>(wolf, out var form))
            Revert((wolf, form));

        if (_mind.TryGetMind(humanoid, out var mindId, out _))
            _role.MindRemoveRole<WerewolfConvertedRoleComponent>(mindId);

        RemComp<WerewolfComponent>(humanoid);
        _popup.PopupEntity(Loc.GetString("werewolf-cured"), humanoid, humanoid, PopupType.Large);
        return true;
    }
}
