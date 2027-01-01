// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Maths.FixedPoint;
using Content.Goobstation.Shared.Disease.Virus;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Labels.EntitySystems;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server.Disease.Virus;

public sealed partial class PandemicSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VirusSystem _virus = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private LabelSystem _label = default!;

    public static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";
    public static readonly ProtoId<ReagentPrototype> VaccineReagent = "Vaccine";

    public const int MaxNameLength = 50;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PandemicComponent, EntInsertedIntoContainerMessage>(UpdateUi);
        SubscribeLocalEvent<PandemicComponent, EntRemovedFromContainerMessage>(UpdateUi);
        SubscribeLocalEvent<PandemicComponent, SolutionContainerChangedEvent>(UpdateUi);
        SubscribeLocalEvent<PandemicComponent, BoundUIOpenedEvent>(UpdateUi);

        Subs.BuiEvents<PandemicComponent>(PandemicUiKey.Key, subs =>
        {
            subs.Event<PandemicCreateCultureMessage>(OnCreateCulture);
            subs.Event<PandemicCreateVaccineMessage>(OnCreateVaccine);
            subs.Event<PandemicRenameMessage>(OnRename);
            subs.Event<PandemicEjectMessage>(OnEject);
        });
    }

    private void UpdateUi<T>(Entity<PandemicComponent> ent, ref T args)
    {
        UpdateUi(ent);
    }

    #region Sample reading

    private bool TryGetSample(EntityUid machine, out EntityUid beaker, out Solution? solution)
    {
        solution = null;
        beaker = default;
        if (_itemSlots.GetItemOrNull(machine, PandemicComponent.BeakerSlotId) is not { } item)
            return false;

        beaker = item;
        if (_solutions.TryGetFitsInDispenser(item, out _, out var sol))
            solution = sol;
        else if (_solutions.TryGetMixableSolution(item, out _, out var mix))
            solution = mix;

        return true;
    }

    /// <summary>
    /// Every virus and antibody in the blood of a sample, in a stable order.
    /// </summary>
    private (List<VirusStrain> Viruses, HashSet<string> Antibodies, bool HasBlood) ReadSample(Solution? solution)
    {
        var viruses = new List<VirusStrain>();
        var antibodies = new HashSet<string>();
        var hasBlood = false;
        if (solution == null)
            return (viruses, antibodies, false);

        foreach (var reagent in solution.Contents)
        {
            if (reagent.Reagent.Data == null)
                continue;

            foreach (var data in reagent.Reagent.Data)
            {
                switch (data)
                {
                    case VirusData virusData:
                        hasBlood = true;
                        foreach (var strain in virusData.Viruses)
                        {
                            if (!viruses.Contains(strain))
                                viruses.Add(strain);
                        }

                        break;
                    case AntibodyData antibodyData:
                        hasBlood = true;
                        antibodies.UnionWith(antibodyData.Resistances);
                        break;
                    case DnaData:
                        hasBlood = true;
                        break;
                }
            }
        }

        return (viruses, antibodies, hasBlood);
    }

    #endregion

    #region UI

    private void UpdateUi(Entity<PandemicComponent> ent)
    {
        var hasBeaker = TryGetSample(ent, out var beaker, out var solution);
        var (viruses, antibodies, hasBlood) = ReadSample(solution);

        var virusInfo = new List<PandemicVirusInfo>();
        for (var i = 0; i < viruses.Count; i++)
        {
            virusInfo.Add(GetInfo(viruses[i], i));
        }

        var antibodyInfo = antibodies
            .OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => new PandemicAntibodyInfo { Id = id, Name = GetAntibodyName(id) })
            .ToList();

        var now = _timing.CurTime;
        var state = new PandemicBoundUserInterfaceState(
            hasBeaker,
            hasBeaker ? Name(beaker) : null,
            hasBlood,
            virusInfo,
            antibodyInfo,
            now >= ent.Comp.NextCulture,
            now >= ent.Comp.NextVaccine);

        _ui.SetUiState(ent.Owner, PandemicUiKey.Key, state);
    }

    private string GetAntibodyName(string id)
    {
        if (!id.StartsWith("adv:"))
        {
            return _proto.TryIndex<EntityPrototype>(id, out var proto) ? proto.Name : id;
        }

        var strain = new VirusStrain();
        foreach (var part in id.Substring(4).Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var neutered = part.EndsWith("~n");
            var symptomId = neutered ? part[..^2] : part;
            strain.Symptoms.Add(new VirusSymptomEntry(symptomId, neutered));
        }

        return _virus.GetVirusName(strain);
    }

    private PandemicVirusInfo GetInfo(VirusStrain strain, int index)
    {
        var info = new PandemicVirusInfo
        {
            Index = index,
            Name = _virus.GetVirusName(strain),
            Advanced = strain.Advanced,
        };

        if (!strain.Advanced)
        {
            if (strain.Preset is { } preset
                && _proto.TryIndex<EntityPrototype>(preset, out var proto)
                && proto.TryGetComponent<VirusComponent>(out var comp, EntityManager.ComponentFactory))
            {
                info.Agent = Loc.GetString(comp.Agent);
                info.Description = comp.Description is { } desc ? Loc.GetString(desc) : proto.Description;
                info.Spread = SpreadText(comp.Spread);
                info.Severity = Loc.GetString($"virus-severity-{comp.Severity.ToString().ToLowerInvariant()}");
                info.Cure = comp.CureText is { } cureText
                    ? Loc.GetString(cureText)
                    : CureText(comp.Cures, comp.NeedsAllCures);
            }

            return info;
        }

        var props = _virus.GetProperties(strain);
        info.CanRename = !_virus.HasCustomName(strain);
        info.Agent = Loc.GetString("virus-agent-advanced");
        info.Spread = SpreadText(props.Spread);
        info.Severity = Loc.GetString($"virus-severity-{props.Severity.ToString().ToLowerInvariant()}");
        info.Cure = CureText(props.Cures, false);
        info.Resistance = props.Resistance;
        info.Stealth = props.Stealth;
        info.StageSpeed = props.StageSpeed;
        info.Transmission = props.Transmission;

        foreach (var entry in strain.Symptoms)
        {
            if (!_proto.TryIndex(entry.Id, out var symptom))
                continue;

            var symptomInfo = new PandemicSymptomInfo
            {
                Name = Loc.GetString(symptom.Name),
                Description = Loc.GetString(symptom.Desc),
                Neutered = entry.Neutered,
                Resistance = symptom.Resistance,
                Stealth = symptom.Stealth,
                StageSpeed = symptom.StageSpeed,
                Transmission = symptom.Transmission,
                Level = symptom.Level,
                Cure = symptom.Cure is { } cure ? ReagentName(cure) : Loc.GetString("virus-cure-none"),
                CureColor = symptom.CureColor,
            };

            foreach (var threshold in symptom.Thresholds)
            {
                symptomInfo.Thresholds.Add(new PandemicThresholdInfo
                {
                    Description = Loc.GetString(threshold.Desc),
                    Met = SharedVirusSystem.MeetsThreshold(props, threshold),
                });
            }

            info.Symptoms.Add(symptomInfo);
        }

        return info;
    }

    private string ReagentName(ProtoId<ReagentPrototype> id)
    {
        return _proto.TryIndex(id, out var reagent) ? reagent.LocalizedName : id.Id;
    }

    private string CureText(List<ProtoId<ReagentPrototype>> cures, bool needsAll)
    {
        if (cures.Count == 0)
            return Loc.GetString("virus-cure-none");

        var names = string.Join(", ", cures.Select(ReagentName));
        return Loc.GetString(needsAll ? "virus-cure-all" : "virus-cure-any", ("cures", names));
    }

    private string SpreadText(VirusSpreadFlags spread)
    {
        if ((spread & VirusSpreadFlags.Special) != 0)
            return Loc.GetString("virus-spread-special");
        if ((spread & VirusSpreadFlags.NonContagious) != 0)
            return Loc.GetString("virus-spread-noncontagious");
        if ((spread & VirusSpreadFlags.Airborne) != 0)
            return Loc.GetString("virus-spread-airborne");
        if ((spread & VirusSpreadFlags.Contact) != 0)
            return Loc.GetString("virus-spread-contact");
        if ((spread & VirusSpreadFlags.Fluids) != 0)
            return Loc.GetString("virus-spread-fluids");
        return Loc.GetString("virus-spread-blood");
    }

    #endregion

    #region Actions

    private bool CheckPower(Entity<PandemicComponent> ent)
    {
        return _power.IsPowered(ent.Owner);
    }

    private void OnCreateCulture(Entity<PandemicComponent> ent, ref PandemicCreateCultureMessage args)
    {
        if (!CheckPower(ent) || _timing.CurTime < ent.Comp.NextCulture)
            return;

        TryGetSample(ent, out _, out var solution);
        var (viruses, _, _) = ReadSample(solution);
        if (args.Index < 0 || args.Index >= viruses.Count)
            return;

        var strain = new VirusStrain(viruses[args.Index]);
        ent.Comp.NextCulture = _timing.CurTime + ent.Comp.CultureCooldown;

        var bottle = Spawn(ent.Comp.CultureBottle, Transform(ent).Coordinates);
        FillBottle(bottle, BloodReagent, FixedPoint2.New(20), new List<ReagentData> { new VirusData { Viruses = { strain } } });
        _label.Label(bottle, _virus.GetVirusName(strain));
        _audio.PlayPvs(ent.Comp.PrintSound, ent);
        _popup.PopupEntity(Loc.GetString("pandemic-culture-created"), ent, args.Actor);
        UpdateUi(ent);
        Timer.Spawn(ent.Comp.CultureCooldown, () =>
        {
            if (!TerminatingOrDeleted(ent))
                UpdateUi(ent);
        });
    }

    private void OnCreateVaccine(Entity<PandemicComponent> ent, ref PandemicCreateVaccineMessage args)
    {
        if (!CheckPower(ent) || _timing.CurTime < ent.Comp.NextVaccine)
            return;

        TryGetSample(ent, out _, out var solution);
        var (_, antibodies, _) = ReadSample(solution);
        if (!antibodies.Contains(args.Id))
            return;

        ent.Comp.NextVaccine = _timing.CurTime + ent.Comp.VaccineCooldown;

        var bottle = Spawn(ent.Comp.VaccineBottle, Transform(ent).Coordinates);
        FillBottle(bottle, VaccineReagent, FixedPoint2.New(15), new List<ReagentData> { new VaccineData { Resistances = { args.Id } } });
        _label.Label(bottle, Loc.GetString("pandemic-vaccine-label", ("name", GetAntibodyName(args.Id))));
        _audio.PlayPvs(ent.Comp.PrintSound, ent);
        _popup.PopupEntity(Loc.GetString("pandemic-vaccine-created"), ent, args.Actor);
        UpdateUi(ent);
        Timer.Spawn(ent.Comp.VaccineCooldown, () =>
        {
            if (!TerminatingOrDeleted(ent))
                UpdateUi(ent);
        });
    }

    private void FillBottle(EntityUid bottle, ProtoId<ReagentPrototype> reagent, FixedPoint2 amount, List<ReagentData> data)
    {
        if (!_solutions.TryGetFitsInDispenser(bottle, out var soln, out _)
            && !_solutions.TryGetMixableSolution(bottle, out soln, out _))
            return;

        _solutions.TryAddReagent(soln.Value, new ReagentQuantity(new ReagentId(reagent, data), amount), out _);
    }

    private void OnRename(Entity<PandemicComponent> ent, ref PandemicRenameMessage args)
    {
        if (!CheckPower(ent))
            return;

        var name = args.Name.Trim();
        if (name.Length == 0)
            return;

        if (name.Length > MaxNameLength)
            name = name[..MaxNameLength];

        TryGetSample(ent, out _, out var solution);
        var (viruses, _, _) = ReadSample(solution);
        if (args.Index < 0 || args.Index >= viruses.Count)
            return;

        var strain = viruses[args.Index];
        if (!strain.Advanced || _virus.HasCustomName(strain))
            return;

        _virus.SetVirusName(strain, name);
        UpdateUi(ent);
    }

    private void OnEject(Entity<PandemicComponent> ent, ref PandemicEjectMessage args)
    {
        if (!_itemSlots.TryGetSlot(ent, PandemicComponent.BeakerSlotId, out var slot))
            return;

        _itemSlots.TryEjectToHands(ent, slot, args.Actor);
    }

    #endregion
}
