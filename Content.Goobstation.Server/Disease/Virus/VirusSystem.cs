// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Goobstation.Server.Disease;
using Content.Goobstation.Shared.Disease.Components;
using Content.Goobstation.Shared.Disease.Virus;
using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Robust.Server.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server.Disease.Virus;

/// <summary>
/// Runs /tg/station-style viruses: stages, symptoms, cures, natural recovery, resistances and spreading.
/// Viruses are disease entities with a <see cref="VirusComponent"/>, kept in the host's disease carrier container.
/// </summary>
public sealed partial class VirusSystem : SharedVirusSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private DiseaseSystem _disease = default!;
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private ChatSystem _chat = default!;

    public static readonly EntProtoId AdvancedVirusPrototype = "VirusAdvanced";

    public static readonly ProtoId<ReagentPrototype> Spaceacillin = "Spaceacilin";

    /// <summary>
    /// Viruses act once per this interval, like a /tg/ life tick.
    /// </summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);

    public const float TickSeconds = 2f;

    /// <summary>
    /// Chance per tick for a newly infected host to only carry the virus, in percent.
    /// </summary>
    public const float CarrierChance = 5f;

    private TimeSpan _nextTick;

    /// <summary>
    /// Names given to advanced viruses at the PanD.E.M.I.C., by virus id.
    /// </summary>
    private readonly Dictionary<string, string> _virusNames = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VirusComponent, MapInitEvent>(OnVirusMapInit);
        SubscribeLocalEvent<VirusComponent, ComponentRemove>(OnVirusRemove);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        InitializeSpread();
        InitializeEffects();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _virusNames.Clear();
    }

    public override TimeSpan CurTime => _timing.CurTime;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateEffects();

        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TickInterval;

        var viruses = new List<Entity<VirusComponent>>();
        var query = EntityQueryEnumerator<VirusComponent>();
        while (query.MoveNext(out var uid, out var virus))
        {
            viruses.Add((uid, virus));
        }

        foreach (var virus in viruses)
        {
            if (TerminatingOrDeleted(virus))
                continue;

            if (virus.Comp.Host == null)
            {
                // a virus put in a carrier by something else, like starting diseases
                if (!_container.TryGetContainingContainer(virus.Owner, out var container)
                    || container.ID != DiseaseCarrierComponent.DiseaseContainerId)
                    continue;

                virus.Comp.Host = container.Owner;
            }

            var host = virus.Comp.Host.Value;
            if (TerminatingOrDeleted(host))
                continue;

            StageAct(host, virus);
        }
    }

    #region Setup

    private void OnVirusMapInit(Entity<VirusComponent> ent, ref MapInitEvent args)
    {
        SetupVirus(ent);
    }

    /// <summary>
    /// Fills in the virus's derived properties from its strain.
    /// </summary>
    private void SetupVirus(Entity<VirusComponent> ent)
    {
        var comp = ent.Comp;
        if (!comp.Advanced && comp.Strain.Preset == null && Prototype(ent) is { } proto)
            comp.Strain.Preset = proto.ID;

        if (comp.Advanced)
        {
            comp.Strain.Preset = null;
            var props = GetProperties(comp.Strain);
            comp.Resistance = props.Resistance;
            comp.Stealth = props.Stealth;
            comp.StageSpeed = props.StageSpeed;
            comp.Transmission = props.Transmission;
            comp.SeverityValue = props.SeverityValue;
            comp.Severity = props.Severity;
            comp.Spread = props.Spread;
            comp.SpreadingModifier = props.SpreadingModifier;
            comp.CureChance = props.CureChance;
            comp.StageProb = props.StageProb;
            comp.Hidden = props.Hidden;
            comp.ProcessDead = props.ProcessDead;
            comp.Inorganic = props.Inorganic;
            comp.Cures = props.Cures;
            comp.NeedsAllCures = true;
        }

        comp.VirusName = GetVirusName(comp.Strain, ent);

        UpdateDiseaseProgress((ent, comp));

        Dirty(ent);
    }

    private void UpdateDiseaseProgress(Entity<VirusComponent> ent)
    {
        var comp = ent.Comp;
        var progress = Math.Max(comp.Stage / (float) Math.Max(comp.MaxStages, 1), 0.01f);
        var complexity = comp.Hidden ? 0f : comp.Advanced ? Math.Max(comp.SeverityValue, 1) * 8f : (int) comp.Severity * 8f;
        _disease.SetVirusDiseaseState(ent.Owner, comp.Strain.GetId().GetHashCode(), progress, complexity);
    }

    /// <summary>
    /// Makes a new virus entity for a host. Does not infect the host.
    /// </summary>
    private Entity<VirusComponent>? CreateVirus(VirusStrain strain, EntityUid host)
    {
        var proto = strain.Preset ?? AdvancedVirusPrototype;
        if (!Proto.HasIndex<EntityPrototype>(proto))
        {
            Log.Error($"Tried to create a virus from unknown prototype {proto}");
            return null;
        }

        var uid = Spawn(proto, new EntityCoordinates(host, default));
        var comp = EnsureComp<VirusComponent>(uid);
        comp.Strain = new VirusStrain(strain);
        comp.Advanced = strain.Advanced;
        SetupVirus((uid, comp));
        return (uid, comp);
    }

    #endregion

    #region Names

    public string GetVirusName(VirusStrain strain, EntityUid? virus = null)
    {
        if (!strain.Advanced)
        {
            if (virus != null)
                return Name(virus.Value);

            return Proto.TryIndex<EntityPrototype>(strain.Preset!.Value, out var proto) ? proto.Name : strain.Preset.Value.Id;
        }

        return _virusNames.TryGetValue(strain.GetId(), out var name)
            ? name
            : Loc.GetString("virus-name-unknown");
    }

    public bool HasCustomName(VirusStrain strain)
    {
        return _virusNames.ContainsKey(strain.GetId());
    }

    /// <summary>
    /// Names every virus with this strain's id, in hosts now and in the future.
    /// </summary>
    public void SetVirusName(VirusStrain strain, string name)
    {
        if (!strain.Advanced)
            return;

        var id = strain.GetId();
        _virusNames[id] = name;

        var query = EntityQueryEnumerator<VirusComponent>();
        while (query.MoveNext(out var uid, out var virus))
        {
            if (!virus.Advanced || virus.Strain.GetId() != id)
                continue;

            virus.VirusName = name;
            Dirty(uid, virus);
        }
    }

    #endregion

    #region Queries

    public List<Entity<VirusComponent>> GetViruses(EntityUid host)
    {
        var result = new List<Entity<VirusComponent>>();
        if (!TryComp<DiseaseCarrierComponent>(host, out var carrier) || carrier.Diseases == null)
            return result;

        foreach (var uid in carrier.Diseases.ContainedEntities)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<VirusComponent>(uid, out var virus))
                continue;

            result.Add((uid, virus));
        }

        return result;
    }

    public bool HasVirus(EntityUid host, string id, [NotNullWhen(true)] out Entity<VirusComponent>? found)
    {
        foreach (var virus in GetViruses(host))
        {
            if (virus.Comp.Strain.GetId() != id)
                continue;

            found = virus;
            return true;
        }

        found = null;
        return false;
    }

    /// <summary>
    /// Spreading and contraction parameters of a strain, without needing a virus entity.
    /// </summary>
    public VirusDefinition GetDefinition(VirusStrain strain)
    {
        if (strain.Advanced)
        {
            var props = GetProperties(strain);
            return new VirusDefinition(props.Spread, props.SpreadingModifier, 41f, props.ProcessDead, props.Inorganic,
                false, null, props.Transmission, props.Resistance, VirusFlags.Curable | VirusFlags.CanCarry | VirusFlags.CanResist);
        }

        if (!Proto.TryIndex<EntityPrototype>(strain.Preset!.Value, out var proto)
            || !proto.TryGetComponent<VirusComponent>(out var comp, _factory))
        {
            return new VirusDefinition(VirusSpreadFlags.Special, 1f, 0f, false, false, false, null, 0, 0, VirusFlags.None);
        }

        return new VirusDefinition(comp.Spread, comp.SpreadingModifier, comp.Infectivity, comp.ProcessDead, comp.Inorganic,
            comp.BypassesImmunity, comp.RequiredOrgan, 0, 0, comp.Flags);
    }

    public bool HasOrgan(EntityUid host, VirusOrgan organ)
    {
        if (!HasComp<BodyComponent>(host))
            return true; // bodiless things like simple mobs are assumed to have what they need

        return organ switch
        {
            VirusOrgan.Lungs => _body.TryGetBodyOrganEntityComps<LungComponent>(host, out _),
            VirusOrgan.Stomach => _body.TryGetBodyOrganEntityComps<StomachComponent>(host, out _),
            VirusOrgan.Heart => _body.TryGetBodyOrganEntityComps<HeartComponent>(host, out _),
            VirusOrgan.Liver => _body.TryGetBodyOrganEntityComps<LiverComponent>(host, out _),
            VirusOrgan.Eyes => _body.TryGetBodyOrganEntityComps<EyesComponent>(host, out _),
            VirusOrgan.Ears => _body.TryGetBodyOrganEntityComps<EarsComponent>(host, out _),
            _ => true,
        };
    }

    #endregion

    #region Infection

    /// <summary>
    /// Whether the host could catch this virus right now, ignoring protective gear.
    /// </summary>
    public bool CanContract(EntityUid host, VirusStrain strain)
    {
        if (!TryComp<VirusHostComponent>(host, out var hostComp))
            return false;

        var def = GetDefinition(strain);
        if (hostComp.VirusImmune && !def.BypassesImmunity)
            return false;

        var id = strain.GetId();
        if (hostComp.Resistances.Contains(id))
            return false;

        if (HasVirus(host, id, out _))
            return false;

        if (!def.ProcessDead && (_mobState.IsDead(host) || hostComp.Undead))
            return false;

        if (hostComp.Inorganic && !def.Inorganic)
            return false;

        if (def.RequiredOrgan is { } organ && !HasOrgan(host, organ))
            return false;

        return true;
    }

    /// <summary>
    /// Infects the host with a new copy of the strain.
    /// Only one advanced virus fits in a host: a new one replaces the old one if its transmission beats the old one's resistance.
    /// </summary>
    public bool TryInfect(EntityUid host, VirusStrain strain, bool force = false)
    {
        if (!HasComp<VirusHostComponent>(host))
        {
            if (!force)
                return false;

            EnsureComp<VirusHostComponent>(host);
        }

        if (!force && !CanContract(host, strain))
            return false;

        if (HasVirus(host, strain.GetId(), out _))
            return false;

        if (strain.Advanced)
        {
            var transmission = GetProperties(strain).Transmission;
            foreach (var existing in GetViruses(host))
            {
                if (!existing.Comp.Advanced)
                    continue;

                if (!force && transmission <= existing.Comp.Resistance)
                    return false;

                Cure(host, existing, false);
            }
        }

        var virus = CreateVirus(strain, host);
        if (virus == null)
            return false;

        EnsureComp<DiseaseCarrierComponent>(host);
        if (!_disease.TryInfect(host, virus.Value.Owner, force: true))
        {
            Del(virus.Value.Owner);
            return false;
        }

        var comp = virus.Value.Comp;
        comp.Host = host;
        if ((comp.Flags & VirusFlags.CanCarry) != 0 && _random.Prob(CarrierChance / 100f))
            comp.Carrier = true;

        StartProcessing(host, virus.Value);
        SyncBlood(host);
        return true;
    }

    /// <summary>
    /// Infects with a simple disease by prototype id.
    /// </summary>
    public bool TryInfect(EntityUid host, EntProtoId preset, bool force = false)
    {
        return TryInfect(host, new VirusStrain { Preset = preset }, force);
    }

    #endregion

    #region Processing

    private VirusSymptomArgs MakeArgs(EntityUid host, Entity<VirusComponent> virus, VirusSymptomState state)
    {
        return new VirusSymptomArgs(host, virus, state, EntityManager, this, _random);
    }

    private void StartProcessing(EntityUid host, Entity<VirusComponent> virus)
    {
        var comp = virus.Comp;
        if (comp.Processing)
            return;

        comp.Processing = true;
        comp.Host = host;

        if (!comp.Advanced)
        {
            comp.SimpleState = new VirusSymptomState { Power = 1f, NextActivation = _timing.CurTime };
            if (comp.Behavior != null && !comp.Carrier)
            {
                var args = MakeArgs(host, virus, comp.SimpleState);
                comp.Behavior.Start(args);
                comp.Behavior.StageChanged(args);
            }

            return;
        }

        TryComp<VirusHostComponent>(host, out var hostComp);
        comp.Symptoms.Clear();
        foreach (var entry in comp.Strain.Symptoms)
        {
            if (!Proto.TryIndex(entry.Id, out var symptom))
                continue;

            var state = new VirusSymptomState
            {
                Id = entry.Id,
                Neutered = entry.Neutered,
                Power = 1f,
                Delay = symptom.Delay,
                DelayVariation = symptom.DelayVariation,
                MessageChance = symptom.MessageChance,
            };

            foreach (var threshold in symptom.Thresholds)
            {
                if (threshold.DescriptionOnly || !MeetsThreshold(comp, threshold))
                    continue;

                if (threshold.Power is { } power)
                    state.Power = power;
                if (threshold.Delay is { } delay)
                    state.Delay = delay;
                if (threshold.DelayVariation is { } variation)
                    state.DelayVariation = variation;
                if (threshold.MessageChance is { } chance)
                    state.MessageChance = chance;
                foreach (var flag in threshold.Flags)
                    state.Flags.Add(flag);
            }

            // symptoms the host has beaten before fire less often
            if (hostComp != null && hostComp.SymptomResistances.Contains(entry.Id))
                state.Delay *= 1.75f;

            state.NextActivation = _timing.CurTime + NextDelay(state);
            comp.Symptoms.Add(state);

            if (entry.Neutered || comp.Carrier || symptom.Behavior == null)
                continue;

            var args = MakeArgs(host, virus, state);
            symptom.Behavior.Start(args);
            symptom.Behavior.StageChanged(args);
        }
    }

    private void EndProcessing(EntityUid host, Entity<VirusComponent> virus)
    {
        var comp = virus.Comp;
        if (!comp.Processing)
            return;

        comp.Processing = false;

        if (!comp.Advanced)
        {
            if (comp.Behavior != null && comp.SimpleState != null && !comp.Carrier)
                comp.Behavior.End(MakeArgs(host, virus, comp.SimpleState));
            comp.SimpleState = null;
            return;
        }

        foreach (var state in comp.Symptoms)
        {
            if (state.Neutered || comp.Carrier || state.Id == null || !Proto.TryIndex(state.Id.Value, out var symptom))
                continue;

            symptom.Behavior?.End(MakeArgs(host, virus, state));
        }

        comp.Symptoms.Clear();
    }

    private TimeSpan NextDelay(VirusSymptomState state)
    {
        var variation = state.Delay * state.DelayVariation;
        var delay = _random.NextFloat(state.Delay - variation, state.Delay + variation);
        return TimeSpan.FromSeconds(Math.Max(delay, 0.1f));
    }

    /// <summary>
    /// Percent chance per second, rolled for a whole tick.
    /// </summary>
    private bool SptProb(float percentPerSecond)
    {
        if (percentPerSecond <= 0)
            return false;

        var chance = 1f - MathF.Pow(1f - Math.Clamp(percentPerSecond / 100f, 0f, 1f), TickSeconds);
        return _random.Prob(chance);
    }

    public void SetStage(EntityUid host, Entity<VirusComponent> virus, int stage)
    {
        var comp = virus.Comp;
        stage = Math.Clamp(stage, 1, comp.MaxStages);
        if (stage == comp.Stage)
            return;

        comp.Stage = stage;
        comp.HalfStage = false;
        if (stage == comp.MaxStages)
            comp.StagePeaked = true;

        Dirty(virus);
        UpdateDiseaseProgress(virus);

        if (comp.Carrier)
            return;

        if (!comp.Advanced)
        {
            if (comp.Behavior != null && comp.SimpleState != null)
                comp.Behavior.StageChanged(MakeArgs(host, virus, comp.SimpleState));
            return;
        }

        foreach (var state in comp.Symptoms)
        {
            if (state.Neutered || state.Id == null || !Proto.TryIndex(state.Id.Value, out var symptom))
                continue;

            symptom.Behavior?.StageChanged(MakeArgs(host, virus, state));
        }
    }

    /// <summary>
    /// One tick of the virus in its host. Mirrors /tg/'s stage_act.
    /// </summary>
    private void StageAct(EntityUid host, Entity<VirusComponent> virus)
    {
        var comp = virus.Comp;
        if (!comp.Processing)
            StartProcessing(host, virus);

        var dead = _mobState.IsDead(host);
        if (dead && !comp.ProcessDead)
            return;

        if (comp.RequiredOrgan is { } organ && !HasOrgan(host, organ))
        {
            Cure(host, virus, false);
            return;
        }

        var spaceacillin = HasReagent(host, Spaceacillin);
        var slowdown = spaceacillin ? 0.5f : 1f;

        // cures
        var cureFraction = GetCureFraction(host, comp);
        if ((comp.Flags & VirusFlags.Curable) != 0 && cureFraction > 0f)
        {
            if (cureFraction >= 1f)
            {
                if (SptProb(comp.CureChance))
                {
                    if ((comp.Flags & VirusFlags.IncrementalCure) != 0 && comp.Stage > 1)
                        SetStage(host, virus, comp.Stage - 1);
                    else
                    {
                        Cure(host, virus);
                        return;
                    }
                }
            }
            else if (SptProb(comp.CureChance * 2f * cureFraction))
            {
                SetStage(host, virus, comp.Stage - 1);
            }
        }
        else if (SptProb(comp.StageProb * slowdown))
        {
            // two half stages per stage
            if (comp.HalfStage || comp.Stage == comp.MaxStages)
                SetStage(host, virus, comp.Stage + 1);
            else
                comp.HalfStage = true;
        }

        if (NaturalRecovery(host, virus, spaceacillin))
            return;

        // airborne spread through breathing
        if ((comp.Spread & VirusSpreadFlags.Airborne) != 0
            && (comp.Spread & (VirusSpreadFlags.Special | VirusSpreadFlags.NonContagious)) == 0
            && !dead
            && SptProb(comp.Infectivity / 4f))
        {
            AirborneSpread(host, virus, BreathSpreadRange, force: false);
        }

        if (comp.Carrier)
            return;

        ActivateSymptoms(host, virus);
    }

    private float GetCureFraction(EntityUid host, VirusComponent comp)
    {
        if (!comp.Advanced)
        {
            if (comp.Cures.Count == 0)
                return 0f;

            var present = comp.Cures.Count(cure => HasReagent(host, cure));
            if (comp.NeedsAllCures)
                return present == comp.Cures.Count ? 1f : 0f;

            return present > 0 ? 1f : 0f;
        }

        var curable = 0;
        var remedied = 0;
        foreach (var state in comp.Symptoms)
        {
            state.Remedied = false;
            if (state.Id == null || !Proto.TryIndex(state.Id.Value, out var symptom) || symptom.Cure == null)
                continue;

            curable++;
            if (!HasReagent(host, symptom.Cure.Value))
                continue;

            state.Remedied = true;
            remedied++;
        }

        return curable == 0 ? 0f : remedied / (float) curable;
    }

    private void ActivateSymptoms(EntityUid host, Entity<VirusComponent> virus)
    {
        var comp = virus.Comp;
        var now = _timing.CurTime;

        if (!comp.Advanced)
        {
            var state = comp.SimpleState;
            if (comp.Behavior == null || state == null || now < state.NextActivation)
                return;

            state.NextActivation = now + NextDelay(state);
            comp.Behavior.Activate(MakeArgs(host, virus, state));
            return;
        }

        // resting with spaceacillin suppresses symptoms a little
        var suppression = Math.Clamp(comp.SymptomOffsets / 400f, 0f, 0.5f);

        foreach (var state in comp.Symptoms.ToArray())
        {
            if (!comp.Processing || TerminatingOrDeleted(virus))
                return;

            if (state.Neutered || state.Remedied || now < state.NextActivation)
                continue;

            state.NextActivation = now + NextDelay(state);

            if (state.Id == null || !Proto.TryIndex(state.Id.Value, out var symptom) || symptom.Behavior == null)
                continue;

            if (symptom.RequiredOrgan is { } organ && !HasOrgan(host, organ))
                continue;

            if (suppression > 0 && _random.Prob(suppression))
                continue;

            symptom.Behavior.Activate(MakeArgs(host, virus, state));
        }
    }

    #endregion

    #region Recovery and cures

    private static float RecoveryCycles(VirusSeverity severity)
    {
        return severity switch
        {
            VirusSeverity.Positive => 15f,
            VirusSeverity.Harmless => 180f,
            VirusSeverity.Minor => 150f,
            VirusSeverity.Medium => 120f,
            VirusSeverity.Harmful => 90f,
            VirusSeverity.Dangerous => 60f,
            VirusSeverity.Biohazard => 40f,
            _ => 0f,
        };
    }

    /// <summary>
    /// The host's immune system slowly fighting the virus off once it has peaked. Returns true if the virus is gone.
    /// </summary>
    private bool NaturalRecovery(EntityUid host, Entity<VirusComponent> virus, bool spaceacillin)
    {
        var comp = virus.Comp;
        if ((comp.Flags & VirusFlags.CanResist) == 0 || (comp.Flags & VirusFlags.Chronic) != 0)
            return false;

        var sleeping = IsSleeping(host);

        if (spaceacillin)
            comp.ChemicalOffsets = Math.Min(comp.ChemicalOffsets + 1, 120);
        if (sleeping || spaceacillin)
            comp.SymptomOffsets = Math.Min(comp.SymptomOffsets + 1, 200);
        else
            comp.SymptomOffsets = Math.Max(comp.SymptomOffsets - 1, 0);

        var malnourished = IsMalnourished(host);

        // beneficial viruses are only fought off with help
        if (comp.Severity == VirusSeverity.Positive && !spaceacillin && !malnourished)
            return false;

        var cycles = RecoveryCycles(comp.Severity);
        if (cycles <= 0f)
            return false;

        if (!comp.StagePeaked)
            return false;

        comp.PeakedCycles += comp.Stage / (float) comp.MaxStages;

        var recovery = comp.PeakedCycles / (cycles / 2f);
        if (comp.Stage == comp.MaxStages)
            recovery *= 1.2f;

        if (spaceacillin)
            recovery += 2f * comp.ChemicalOffsets / 120f;

        if (malnourished)
            recovery -= 3f;

        if (TryComp<VirusHostComponent>(host, out var hostComp))
        {
            foreach (var entry in comp.Strain.Symptoms)
            {
                if (!entry.Neutered && hostComp.SymptomResistances.Contains(entry.Id))
                    recovery += 1.5f;
            }
        }

        if (sleeping)
        {
            var comfort = 1;
            if (InDarkness(host))
                comfort++;
            if (IsBuckled(host))
                comfort++;
            recovery += 0.6f * comfort * 2f;
        }

        if (recovery <= 0f || !SptProb(recovery))
            return false;

        // resistant viruses shrug off the immune system sometimes
        var failure = Math.Clamp(comp.Resistance * 1.5f, 0f, 50f);
        if (_random.Prob(failure / 100f))
            return false;

        if (comp.Stage > 1)
        {
            SetStage(host, virus, comp.Stage - 1);
            return false;
        }

        if (!_random.Prob(Math.Clamp(comp.CureChance * 6f, 0f, 100f) / 100f))
            return false;

        Cure(host, virus);
        return true;
    }

    /// <summary>
    /// Removes the virus from the host. With <paramref name="addResistance"/>, the host can't catch it again
    /// and gets resistance to its symptoms.
    /// </summary>
    public void Cure(EntityUid host, Entity<VirusComponent> virus, bool addResistance = true)
    {
        var comp = virus.Comp;
        EndProcessing(host, virus);

        if (addResistance && (comp.Flags & VirusFlags.CanResist) != 0 && TryComp<VirusHostComponent>(host, out var hostComp))
        {
            hostComp.Resistances.Add(comp.Strain.GetId());
            foreach (var entry in comp.Strain.Symptoms)
            {
                if (entry.Neutered || !Proto.TryIndex(entry.Id, out var symptom) || symptom.ImmunityProof)
                    continue;

                hostComp.SymptomResistances.Add(entry.Id);
            }

            Dirty(host, hostComp);
        }

        comp.Host = null;
        _disease.TryCure(host, virus.Owner);
        SyncBlood(host);
    }

    public void CureAll(EntityUid host, bool addResistance = true)
    {
        foreach (var virus in GetViruses(host))
        {
            Cure(host, virus, addResistance);
        }
    }

    /// <summary>
    /// Makes the host immune to these viruses, curing them if present.
    /// </summary>
    public void Immunize(EntityUid host, IEnumerable<string> ids)
    {
        if (!TryComp<VirusHostComponent>(host, out var hostComp))
            return;

        var set = ids.ToHashSet();
        if (set.Count == 0)
            return;

        foreach (var virus in GetViruses(host))
        {
            if (set.Contains(virus.Comp.Strain.GetId()))
                Cure(host, virus);
        }

        hostComp.Resistances.UnionWith(set);
        Dirty(host, hostComp);
        SyncBlood(host);
    }

    private void OnVirusRemove(Entity<VirusComponent> ent, ref ComponentRemove args)
    {
        if (ent.Comp.Host is not { } host || TerminatingOrDeleted(host))
            return;

        // removed by something else, like rejuvenation
        EndProcessing(host, ent);
        ent.Comp.Host = null;
        SyncBlood(host);
    }

    #endregion
}

/// <summary>
/// How a virus spreads and who it can infect.
/// </summary>
public readonly record struct VirusDefinition(
    VirusSpreadFlags Spread,
    float SpreadingModifier,
    float Infectivity,
    bool ProcessDead,
    bool Inorganic,
    bool BypassesImmunity,
    VirusOrgan? RequiredOrgan,
    int Transmission,
    int Resistance,
    VirusFlags Flags);
