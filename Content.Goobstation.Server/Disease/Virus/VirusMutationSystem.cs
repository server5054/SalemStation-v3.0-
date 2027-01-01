// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Maths.FixedPoint;
using Content.Goobstation.Shared.Disease.Virus;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Goobstation.Server.Disease.Virus;

/// <summary>
/// Virology: viruses in blood outside a body are changed by mutagens (virus food and friends),
/// and advanced viruses from different blood mix together.
/// </summary>
public sealed partial class VirusMutationSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VirusSystem _virus = default!;

    /// <summary>
    /// The most mutations a single solution change can do, to stay cheap with big beakers.
    /// </summary>
    public const int MaxMutationsPerChange = 50;

    private bool _updating;

    private readonly Dictionary<ProtoId<ReagentPrototype>, VirusMutagenPrototype> _mutagens = new();
    private readonly List<VirusSymptomPrototype> _symptoms = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SolutionComponent, SolutionChangedEvent>(OnSolutionChanged);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<VirusCultureComponent, MapInitEvent>(OnCultureMapInit);
        CachePrototypes();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<VirusMutagenPrototype>() || args.WasModified<VirusSymptomPrototype>())
            CachePrototypes();
    }

    private void CachePrototypes()
    {
        _mutagens.Clear();
        foreach (var mutagen in _proto.EnumeratePrototypes<VirusMutagenPrototype>())
        {
            _mutagens[mutagen.Reagent] = mutagen;
        }

        _symptoms.Clear();
        _symptoms.AddRange(_proto.EnumeratePrototypes<VirusSymptomPrototype>()
            .Where(s => s.NaturallyOccurring && s.Level > 0)
            .OrderBy(s => s.ID));
    }

    private int _sampleNumber;

    private void OnCultureMapInit(Entity<VirusCultureComponent> ent, ref MapInitEvent args)
    {
        var comp = ent.Comp;
        VirusStrain strain;
        if (comp.RandomSymptoms > 0)
            strain = RandomStrain(comp.RandomSymptoms, comp.MinLevel, comp.MaxLevel);
        else if (comp.Strain != null)
            strain = new VirusStrain(comp.Strain);
        else
            return;

        if (strain.Advanced && !_virus.HasCustomName(strain))
        {
            if (comp.VirusName is { } name)
                _virus.SetVirusName(strain, Loc.GetString(name));
            else if (comp.RandomSymptoms > 0)
                _virus.SetVirusName(strain, Loc.GetString("virus-name-sample", ("number", ++_sampleNumber)));
        }

        if (!_solutions.EnsureSolutionEntity(ent.Owner, comp.Solution, out var soln, FixedPoint2.New(comp.Amount)))
            return;

        var data = new List<ReagentData> { new VirusData { Viruses = { strain } } };
        _solutions.TryAddReagent(soln.Value, new ReagentQuantity(new ReagentId(comp.Reagent, data), FixedPoint2.New(comp.Amount)), out _);
    }

    private void OnSolutionChanged(Entity<SolutionComponent> ent, ref SolutionChangedEvent args)
    {
        if (_updating)
            return;

        // bodies don't brew viruses
        if (TryComp<ContainedSolutionComponent>(ent, out var contained) && HasComp<BloodstreamComponent>(contained.Container))
            return;

        var solution = ent.Comp.Solution;
        if (!HasVirusBlood(solution))
            return;

        _updating = true;
        try
        {
            if (Process(solution))
                _solutions.UpdateChemicals(ent, false);
        }
        finally
        {
            _updating = false;
        }
    }

    private static bool HasVirusBlood(Solution solution)
    {
        foreach (var reagent in solution.Contents)
        {
            if (reagent.Reagent.Data == null)
                continue;

            foreach (var data in reagent.Reagent.Data)
            {
                if (data is VirusData { Viruses.Count: > 0 })
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Mixes and mutates the viruses in a solution. Returns whether anything changed.
    /// </summary>
    public bool Process(Solution solution)
    {
        var changed = MixViruses(solution);

        for (var i = 0; i < MaxMutationsPerChange; i++)
        {
            var mutagen = FindMutagen(solution);
            if (mutagen == null)
                break;

            solution.RemoveReagent(mutagen.Reagent, FixedPoint2.New(1), ignoreReagentData: true);
            MutateAll(solution, mutagen);
            changed = true;
        }

        return changed;
    }

    private VirusMutagenPrototype? FindMutagen(Solution solution)
    {
        foreach (var reagent in solution.Contents)
        {
            if (reagent.Quantity <= 0)
                continue;

            if (_mutagens.TryGetValue(reagent.Reagent.Prototype, out var mutagen))
                return mutagen;
        }

        return null;
    }

    /// <summary>
    /// Blood entries in a solution with advanced viruses in them.
    /// </summary>
    private List<(ReagentQuantity Reagent, VirusData Data)> GetVirusEntries(Solution solution)
    {
        var result = new List<(ReagentQuantity, VirusData)>();
        foreach (var reagent in solution.Contents)
        {
            if (reagent.Reagent.Data == null)
                continue;

            foreach (var data in reagent.Reagent.Data)
            {
                if (data is VirusData { Viruses.Count: > 0 } virusData)
                    result.Add((reagent, virusData));
            }
        }

        return result;
    }

    private void ReplaceData(Solution solution, ReagentQuantity reagent, VirusData newData)
    {
        var data = reagent.Reagent.Data?.Where(d => d is not VirusData).ToList() ?? new List<ReagentData>();
        if (newData.Viruses.Count > 0)
            data.Add(newData);

        solution.RemoveReagent(reagent.Reagent, reagent.Quantity);
        solution.AddReagent(new ReagentId(reagent.Reagent.Prototype, data), reagent.Quantity);
    }

    /// <summary>
    /// Advanced viruses in different blood in the same container merge their symptoms.
    /// </summary>
    private bool MixViruses(Solution solution)
    {
        var entries = GetVirusEntries(solution);
        if (entries.Count < 2)
            return false;

        var distinct = entries.Select(e => e.Data).Distinct().ToList();
        if (distinct.Count < 2)
            return false;

        var advanced = new List<VirusStrain>();
        var simple = new List<VirusStrain>();
        foreach (var data in distinct)
        {
            foreach (var strain in data.Viruses)
            {
                var list = strain.Advanced ? advanced : simple;
                if (!list.Contains(strain))
                    list.Add(strain);
            }
        }

        var merged = new List<VirusStrain>();
        merged.AddRange(simple.Select(s => new VirusStrain(s)));

        if (advanced.Count > 0)
        {
            var result = new VirusStrain(advanced[0]);
            foreach (var other in advanced.Skip(1))
            {
                if (!other.Mutable || !result.Mutable)
                    continue;

                foreach (var symptom in other.Symptoms)
                {
                    if (!result.HasSymptom(symptom.Id))
                        result.Symptoms.Add(new VirusSymptomEntry(symptom.Id, symptom.Neutered));
                }
            }

            while (result.Symptoms.Count > SharedVirusSystem.SymptomLimit)
            {
                result.Symptoms.RemoveAt(_random.Next(result.Symptoms.Count));
            }

            merged.Add(result);
        }

        var mergedData = new VirusData { Viruses = merged };
        foreach (var (reagent, _) in entries)
        {
            ReplaceData(solution, reagent, (VirusData) mergedData.Clone());
        }

        return true;
    }

    private void MutateAll(Solution solution, VirusMutagenPrototype mutagen)
    {
        foreach (var (reagent, data) in GetVirusEntries(solution))
        {
            var newData = (VirusData) data.Clone();
            var changed = false;
            foreach (var strain in newData.Viruses)
            {
                if (!strain.Advanced || !strain.Mutable)
                    continue;

                changed |= Mutate(strain, mutagen);
            }

            if (changed)
                ReplaceData(solution, reagent, newData);
        }
    }

    public bool Mutate(VirusStrain strain, VirusMutagenPrototype mutagen)
    {
        return mutagen.Mutation switch
        {
            VirusMutation.Evolve => Evolve(strain, mutagen.MinLevel, mutagen.MaxLevel),
            VirusMutation.Devolve => Devolve(strain),
            VirusMutation.Neuter => Neuter(strain),
            _ => false,
        };
    }

    /// <summary>
    /// Adds a random naturally occurring symptom in the level range. A seventh symptom replaces a random one.
    /// </summary>
    public bool Evolve(VirusStrain strain, int minLevel, int maxLevel)
    {
        var options = _symptoms
            .Where(s => s.Level >= minLevel && s.Level <= maxLevel && !strain.HasSymptom(s.ID))
            .ToList();

        if (options.Count == 0)
            return false;

        var symptom = _random.Pick(options);
        if (strain.Symptoms.Count >= SharedVirusSystem.SymptomLimit)
            strain.Symptoms.RemoveAt(_random.Next(strain.Symptoms.Count));

        strain.Symptoms.Add(new VirusSymptomEntry(symptom.ID, symptom.NeuterOnAdd));
        return true;
    }

    public bool Devolve(VirusStrain strain)
    {
        if (strain.Symptoms.Count <= 1)
            return false;

        strain.Symptoms.RemoveAt(_random.Next(strain.Symptoms.Count));
        return true;
    }

    public bool Neuter(VirusStrain strain)
    {
        var options = strain.Symptoms.Where(s => !s.Neutered).ToList();
        if (options.Count == 0)
            return false;

        _random.Pick(options).Neutered = true;
        return true;
    }

    /// <summary>
    /// A random advanced virus made of symptoms between the levels.
    /// </summary>
    public VirusStrain RandomStrain(int symptoms, int minLevel = 1, int maxLevel = 9)
    {
        var strain = new VirusStrain();
        for (var i = 0; i < symptoms; i++)
        {
            Evolve(strain, minLevel, maxLevel);
        }

        return strain;
    }
}
