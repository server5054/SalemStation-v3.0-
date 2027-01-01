using System.Linq;
using Content.Server._DV.StationEvents.Components;
using Content.Server.Psionics;
using Content.Server.StationEvents.Events;
using Content.Shared._DV.Psionics.Components;
using Content.Shared._DV.Psionics.Systems;
using Content.Shared.Abilities.Psionics;
using Content.Shared.GameTicking.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Random;

namespace Content.Server._DV.StationEvents.Events;

public sealed class GlimmerRestyleRule : StationEventSystem<GlimmerRestyleRuleComponent>
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly MobStateSystem _mob = default!;
    [Dependency] private readonly MarkingManager _markingManager = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedPsionicSystem _psionic = default!;

    protected override void Started(EntityUid uid, GlimmerRestyleRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        var query = EntityQueryEnumerator<HumanoidAppearanceComponent, MobStateComponent>();
        List<(EntityUid, HumanoidAppearanceComponent)> potentialTargets = new();
        while (query.MoveNext(out var entity, out var humanoid, out var mobState))
        {
            if (!_mob.IsAlive(entity, mobState) || !HasComp<PotentialPsionicComponent>(entity))
                continue;

            if (_psionic.CanBeTargeted(entity))
                potentialTargets.Add((entity, humanoid));
        }

        _random.Shuffle(potentialTargets);
        var targetsToRestyle = _random.Next(comp.MinimumTargets, comp.MaximumTargets);

        foreach (var (entity, humanoid) in potentialTargets)
        {
            if (targetsToRestyle-- <= 0)
                break;

            var changedHair = TryApplyRestyle(humanoid, MarkingCategories.Hair, comp.BaldChance);
            var changedFacialHair = TryApplyRestyle(humanoid, MarkingCategories.FacialHair, comp.CleanShavenChance);

            if (!changedHair && !changedFacialHair)
                continue;

            _popup.PopupEntity(Loc.GetString("glimmer-restyle-event"), entity, entity, PopupType.Medium);
            Dirty(entity, humanoid);
        }
    }

    private bool TryApplyRestyle(HumanoidAppearanceComponent humanoid, MarkingCategories category, float noMarkingsChance)
    {
        var available = _markingManager.MarkingsByCategoryAndSpeciesAndSex(category, humanoid.Species, humanoid.Sex);
        if (available.Count == 0)
            return false;

        var hadMarkings = humanoid.MarkingSet.TryGetCategory(category, out var existing) && existing.Count > 0;
        humanoid.MarkingSet.RemoveCategory(category);

        if (_random.Prob(noMarkingsChance))
            return hadMarkings;

        var proto = _random.Pick(available.Values.ToList());
        var color = new Color(_random.NextFloat(), _random.NextFloat(), _random.NextFloat());
        var marking = new Marking(proto.ID, Enumerable.Repeat(color, proto.Sprites.Count).ToList());
        humanoid.MarkingSet.AddBack(category, marking);
        return true;
    }
}
