// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// Turns a disease entity into a /tg/station-style virus: it goes through stages, has cures,
/// spreads by its vectors and, if advanced, is built from symptoms.
/// Lives on the same entity as <see cref="Components.DiseaseComponent"/>, inside a disease carrier.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VirusComponent : Component
{
    /// <summary>
    /// What this virus is. For advanced viruses, the symptoms.
    /// </summary>
    [DataField, AutoNetworkedField]
    public VirusStrain Strain = new();

    /// <summary>
    /// Whether this is an advanced, engineerable virus. Simple diseases have fixed behaviour.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Advanced = true;

    /// <summary>
    /// Display name. Advanced viruses get their name from the virus archive.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string VirusName = string.Empty;

    [DataField, AutoNetworkedField]
    public LocId Agent = "virus-agent-advanced";

    [DataField, AutoNetworkedField]
    public LocId Form = "virus-form-advanced";

    [DataField, AutoNetworkedField]
    public LocId? Description;

    #region Definition

    [DataField, AutoNetworkedField]
    public int MaxStages = 5;

    /// <summary>
    /// Percent chance per second (doubled, with half stages) to advance a stage.
    /// </summary>
    [DataField]
    public float StageProb = 2f;

    /// <summary>
    /// Percent chance per second to be cured while the cure is present.
    /// </summary>
    [DataField]
    public float CureChance = 4f;

    /// <summary>
    /// Cure reagents of simple diseases.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<ReagentPrototype>> Cures = new();

    [DataField, AutoNetworkedField]
    public bool NeedsAllCures = true;

    /// <summary>
    /// Overrides the generated cure text, e.g. for diseases cured by rest.
    /// </summary>
    [DataField, AutoNetworkedField]
    public LocId? CureText;

    [DataField]
    public VirusFlags Flags = VirusFlags.Curable | VirusFlags.CanCarry | VirusFlags.CanResist;

    [DataField, AutoNetworkedField]
    public VirusSpreadFlags Spread = VirusSpreadFlags.Airborne | VirusSpreadFlags.Fluids | VirusSpreadFlags.Contact;

    /// <summary>
    /// Percent chance per second to try to spread through the air while breathing.
    /// </summary>
    [DataField]
    public float Infectivity = 41f;

    [DataField]
    public float SpreadingModifier = 1f;

    [DataField, AutoNetworkedField]
    public VirusSeverity Severity = VirusSeverity.Harmless;

    /// <summary>
    /// Organ the host needs to contract and keep the virus.
    /// </summary>
    [DataField]
    public VirusOrgan? RequiredOrgan;

    /// <summary>
    /// Ignores species virus immunity.
    /// </summary>
    [DataField]
    public bool BypassesImmunity;

    [DataField]
    public bool ProcessDead;

    [DataField]
    public bool Inorganic;

    /// <summary>
    /// Behaviour of simple diseases, run every tick the disease acts.
    /// </summary>
    [DataField]
    public VirusSymptomBehavior? Behavior;

    /// <summary>
    /// Advanced viruses: hidden from health analyzers and HUDs.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Hidden;

    #endregion

    #region Advanced properties

    [ViewVariables, AutoNetworkedField]
    public int Resistance;

    [ViewVariables, AutoNetworkedField]
    public int Stealth;

    [ViewVariables, AutoNetworkedField]
    public int StageSpeed;

    [ViewVariables, AutoNetworkedField]
    public int Transmission;

    [ViewVariables, AutoNetworkedField]
    public int SeverityValue;

    #endregion

    #region State

    /// <summary>
    /// The entity this virus is in, if any.
    /// </summary>
    [ViewVariables]
    public EntityUid? Host;

    [DataField, AutoNetworkedField]
    public int Stage = 1;

    [ViewVariables]
    public bool HalfStage;

    [ViewVariables]
    public bool StagePeaked;

    [ViewVariables]
    public float PeakedCycles;

    [ViewVariables]
    public int SymptomOffsets;

    [ViewVariables]
    public int ChemicalOffsets;

    /// <summary>
    /// Whether the symptoms have been started in the current host.
    /// </summary>
    [ViewVariables]
    public bool Processing;

    /// <summary>
    /// The host only carries the virus and suffers no symptoms.
    /// </summary>
    [DataField]
    public bool Carrier;

    [ViewVariables]
    public List<VirusSymptomState> Symptoms = new();

    /// <summary>
    /// State used by <see cref="Behavior"/>.
    /// </summary>
    [ViewVariables]
    public VirusSymptomState? SimpleState;

    #endregion
}

/// <summary>
/// Runtime state of a symptom inside a host.
/// </summary>
public sealed class VirusSymptomState
{
    public ProtoId<VirusSymptomPrototype>? Id;
    public bool Neutered;
    public bool Remedied;
    public TimeSpan NextActivation;
    public float Power = 1f;
    public float Delay = 1f;
    public float DelayVariation = 0.25f;
    public float MessageChance = 10f;
    public readonly HashSet<string> Flags = new();

    /// <summary>
    /// Components this symptom added to the host, so only those get removed again.
    /// </summary>
    public readonly HashSet<string> AddedComponents = new();

    /// <summary>
    /// Free-form timers and values for behaviours.
    /// </summary>
    public readonly Dictionary<string, TimeSpan> Timers = new();

    public readonly Dictionary<string, float> Values = new();

    public bool HasFlag(string flag) => Flags.Contains(flag);
}

[Flags, Serializable, NetSerializable]
public enum VirusFlags : byte
{
    None = 0,
    Curable = 1 << 0,
    CanCarry = 1 << 1,
    CanResist = 1 << 2,
    Chronic = 1 << 3,
    /// <summary>
    /// Cures lower the stage instead of curing outright.
    /// </summary>
    IncrementalCure = 1 << 4,
}

[Flags, Serializable, NetSerializable]
public enum VirusSpreadFlags : byte
{
    None = 0,
    Special = 1 << 0,
    NonContagious = 1 << 1,
    Blood = 1 << 2,
    Fluids = 1 << 3,
    Contact = 1 << 4,
    Airborne = 1 << 5,
}

/// <summary>
/// Severity, in order of danger.
/// </summary>
[Serializable, NetSerializable]
public enum VirusSeverity : byte
{
    Uncurable,
    Positive,
    Harmless,
    Minor,
    Medium,
    Harmful,
    Dangerous,
    Biohazard,
}
