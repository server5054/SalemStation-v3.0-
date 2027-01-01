// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Goobstation.Shared.Disease;
using Content.Goobstation.Shared.Disease.Virus;
using Content.Server.Body.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Goobstation.Maths.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Goobstation.Server.Disease.Virus;

public sealed partial class VirusSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    public const float BreathSpreadRange = 2f;

    public static readonly ProtoId<DiseaseSpreadPrototype> AerialSpread = "Aerial";
    public static readonly ProtoId<DiseaseSpreadPrototype> ContactSpread = "Contact";
    public static readonly ProtoId<DiseaseSpreadPrototype> FluidSpread = "Fluids";

    private void InitializeSpread()
    {
        SubscribeLocalEvent<VirusHostComponent, ReactionEntityEvent>(OnReaction);
        SubscribeLocalEvent<VirusHostComponent, ContactInteractionEvent>(OnContact);
    }

    /// <summary>
    /// Infected blood and vomit splashed on, injected or swallowed. Also vaccines and antibodies.
    /// </summary>
    private void OnReaction(Entity<VirusHostComponent> ent, ref ReactionEntityEvent args)
    {
        var data = args.ReagentQuantity.Reagent.Data;
        if (data == null)
            return;

        var internalRoute = args.Method is ReactionMethod.Injection or ReactionMethod.Ingestion;

        foreach (var entry in data)
        {
            switch (entry)
            {
                case VirusData viruses:
                    foreach (var strain in viruses.Viruses.ToList())
                    {
                        var def = GetDefinition(strain);
                        if ((def.Spread & (VirusSpreadFlags.Special | VirusSpreadFlags.NonContagious)) != 0)
                            continue;

                        if (internalRoute)
                            TryInfect(ent, strain);
                        else if (args.Method == ReactionMethod.Touch && (def.Spread & VirusSpreadFlags.Fluids) != 0)
                            ContactContract(ent, strain, def, FluidSpread);
                    }

                    break;
                case VaccineData vaccine when internalRoute:
                    Immunize(ent, vaccine.Resistances);
                    break;
                case AntibodyData antibodies when internalRoute:
                    Immunize(ent, antibodies.Resistances);
                    break;
            }
        }
    }

    /// <summary>
    /// Skin contact: hugs, punches, pulling, handing things over...
    /// </summary>
    private void OnContact(Entity<VirusHostComponent> ent, ref ContactInteractionEvent args)
    {
        var other = args.Other;
        if (!HasComp<VirusHostComponent>(other))
            return;

        foreach (var virus in GetViruses(ent))
        {
            var comp = virus.Comp;
            if ((comp.Spread & VirusSpreadFlags.Contact) == 0
                || (comp.Spread & (VirusSpreadFlags.Special | VirusSpreadFlags.NonContagious)) != 0)
                continue;

            ContactContract(other, comp.Strain, GetDefinition(comp.Strain), ContactSpread);
        }
    }

    /// <summary>
    /// Multiplier from protective gear for a spread type, 0 to 1.
    /// </summary>
    private float IncomingProtection(EntityUid target, ProtoId<DiseaseSpreadPrototype> type)
    {
        var ev = new DiseaseIncomingSpreadAttemptEvent(1f, 1f, type);
        RaiseLocalEvent(target, ref ev);
        return Math.Clamp(ev.Power * ev.Chance, 0f, 1f);
    }

    private float OutgoingProtection(EntityUid source, ProtoId<DiseaseSpreadPrototype> type)
    {
        var ev = new DiseaseOutgoingSpreadAttemptEvent(1f, 1f, type);
        RaiseLocalEvent(source, ref ev);
        return Math.Clamp(ev.Power * ev.Chance, 0f, 1f);
    }

    /// <summary>
    /// Contracting a virus through the skin. Biological protection on the body blocks it.
    /// </summary>
    public bool ContactContract(EntityUid target, VirusStrain strain, VirusDefinition def, ProtoId<DiseaseSpreadPrototype> type)
    {
        if (_random.Prob(Math.Clamp(15f / def.SpreadingModifier, 0f, 100f) / 100f))
            return false;

        if (!_random.Prob(IncomingProtection(target, type)))
            return false;

        return TryInfect(target, strain);
    }

    /// <summary>
    /// Breathing in a virus.
    /// </summary>
    public bool AirborneContract(EntityUid target, VirusStrain strain, VirusDefinition def)
    {
        if (!_random.Prob(Math.Clamp(50f * def.SpreadingModifier - 1f, 0f, 50f) / 100f))
            return false;

        if (_internals.AreInternalsWorking(target) && _random.Prob(0.75f))
            return false;

        if (HasReagent(target, Spaceacillin) && _random.Prob(0.75f))
            return false;

        if (!HasOrgan(target, VirusOrgan.Lungs))
            return false;

        if (!_random.Prob(IncomingProtection(target, AerialSpread)))
            return false;

        return TryInfect(target, strain);
    }

    public override bool AirborneSpread(EntityUid host, Entity<VirusComponent> virus, float range, bool force = true, bool requireFacing = false)
    {
        var comp = virus.Comp;
        if ((comp.Spread & (VirusSpreadFlags.Special | VirusSpreadFlags.NonContagious)) != 0)
            return false;

        if (!force && (comp.Spread & VirusSpreadFlags.Airborne) == 0)
            return false;

        // can't spread through a closed mask or internals
        if (_internals.AreInternalsWorking(host))
            return false;

        if (!_random.Prob(OutgoingProtection(host, AerialSpread)))
            return false;

        var def = GetDefinition(comp.Strain);
        var xform = Transform(host);
        var facing = Vector2.Zero;
        if (requireFacing)
            facing = xform.LocalRotation.ToWorldVec();

        var hostPos = _transformSystem.GetWorldPosition(xform);
        var spread = false;
        foreach (var target in _lookup.GetEntitiesInRange<VirusHostComponent>(xform.Coordinates, range))
        {
            if (target.Owner == host)
                continue;

            if (requireFacing)
            {
                var dir = _transformSystem.GetWorldPosition(target.Owner) - hostPos;
                if (dir.LengthSquared() > 0.01f && Vector2.Dot(Vector2.Normalize(dir), facing) < 0.5f)
                    continue;
            }

            if (!_interaction.InRangeUnobstructed(host, target.Owner, range))
                continue;

            spread |= AirborneContract(target, comp.Strain, def);
        }

        return spread;
    }

    #region Blood

    /// <summary>
    /// Puts the host's viruses and antibodies into their blood, so samples, splashes and transfusions carry them.
    /// </summary>
    public void SyncBlood(EntityUid host)
    {
        if (!TryComp<BloodstreamComponent>(host, out var blood))
            return;

        var viruses = GetViruses(host)
            .Where(v => (v.Comp.Spread & VirusSpreadFlags.Special) == 0)
            .Select(v => new VirusStrain(v.Comp.Strain))
            .ToList();

        var extra = new List<ReagentData>();
        if (viruses.Count > 0)
            extra.Add(new VirusData { Viruses = viruses });
        if (TryComp<VirusHostComponent>(host, out var hostComp) && hostComp.Resistances.Count > 0)
            extra.Add(new AntibodyData { Resistances = new HashSet<string>(hostComp.Resistances) });

        var baseData = _bloodstream.GetEntityBloodData((host, blood));
        var newData = baseData.Where(d => d is not VirusData and not AntibodyData).ToList();
        newData.AddRange(extra);

        _bloodstream.SetEntityBloodData((host, blood), newData);

        if (!_solutions.TryGetSolution(host, blood.BloodSolutionName, out var solutionEnt, out var solution))
            return;

        var bloodReagents = blood.BloodReferenceSolution.Contents.Select(r => r.Reagent.Prototype).ToHashSet();
        foreach (var reagent in solution.Contents.ToArray())
        {
            if (!bloodReagents.Contains(reagent.Reagent.Prototype))
                continue;

            var data = reagent.Reagent.Data?.Where(d => d is not VirusData and not AntibodyData).ToList() ?? new List<ReagentData>();
            data.AddRange(extra.Select(d => d.Clone()));
            var newId = new ReagentId(reagent.Reagent.Prototype, data);
            if (newId.Equals(reagent.Reagent))
                continue;

            solution.RemoveReagent(reagent.Reagent, reagent.Quantity);
            solution.AddReagent(newId, reagent.Quantity);
        }

        _solutions.UpdateChemicals(solutionEnt.Value, false);
    }

    #endregion
}
