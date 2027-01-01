// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Werewolf.Roles;
using Content.Server.Objectives.Systems;
using Content.Server.Revolutionary.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Objectives.Components;
using Content.Shared.Roles;

namespace Content.Goobstation.Server.Werewolf.Objectives;

public sealed partial class WerewolfObjectiveSystem : EntitySystem
{
    [Dependency] private NumberObjectiveSystem _number = default!;
    [Dependency] private SharedRoleSystem _role = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WerewolfSystem _werewolf = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WerewolfPackConditionComponent, ObjectiveGetProgressEvent>(OnPackGetProgress);
        SubscribeLocalEvent<WerewolfFedConditionComponent, ObjectiveGetProgressEvent>(OnFedGetProgress);
        SubscribeLocalEvent<WerewolfAlphaConditionComponent, ObjectiveGetProgressEvent>(OnAlphaGetProgress);
    }

    private void OnAlphaGetProgress(Entity<WerewolfAlphaConditionComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        args.Progress = args.Mind.OwnedEntity is { } body && !_mobState.IsDead(body)
            ? GetCommandControl()
            : 0f;
    }

    /// <summary>
    /// The fraction of command staff that is dead or part of a werewolf pack.
    /// </summary>
    public float GetCommandControl()
    {
        var total = 0;
        var controlled = 0;

        // Includes paused entities, since the body of a transformed werewolf is paused.
        var query = AllEntityQuery<CommandStaffComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            total++;
            if (_werewolf.IsWerewolf(uid) || _mobState.IsDead(uid))
                controlled++;
        }

        return total == 0 ? 1f : (float) controlled / total;
    }

    private void OnPackGetProgress(Entity<WerewolfPackConditionComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        var target = _number.GetTarget(ent);
        var pack = _role.MindHasRole<WerewolfRoleComponent>(args.MindId, out var role)
            ? role.Value.Comp2.PackSize
            : 0;

        args.Progress = target != 0 ? MathF.Min((float) pack / target, 1f) : 1f;
    }

    private void OnFedGetProgress(Entity<WerewolfFedConditionComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        if (args.Mind.OwnedEntity is not { } body
            || _mobState.IsDead(body)
            || !TryComp<HungerComponent>(body, out var hunger))
        {
            args.Progress = 0f;
            return;
        }

        var needed = hunger.Thresholds[ent.Comp.Threshold];
        if (needed <= 0)
        {
            args.Progress = 1f;
            return;
        }

        args.Progress = MathF.Min(_hunger.GetHunger(hunger) / needed, 1f);
    }
}
