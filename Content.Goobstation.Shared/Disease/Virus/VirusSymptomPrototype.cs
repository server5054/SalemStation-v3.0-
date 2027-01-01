// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// A symptom that can be part of an advanced (engineered) virus.
/// Ported from /tg/station's advanced disease symptoms.
/// The stats of all symptoms on a virus are summed to get the virus's stats.
/// </summary>
[Prototype("virusSymptom")]
public sealed partial class VirusSymptomPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Desc;

    /// <summary>
    /// Positive values make the virus harder to notice.
    /// </summary>
    [DataField]
    public int Stealth;

    /// <summary>
    /// Positive values make the virus harder to cure.
    /// </summary>
    [DataField]
    public int Resistance;

    /// <summary>
    /// Positive values make the virus progress through stages faster.
    /// </summary>
    [DataField]
    public int StageSpeed;

    /// <summary>
    /// Positive values make the virus spread more easily.
    /// </summary>
    [DataField]
    public int Transmission;

    /// <summary>
    /// How hard this symptom is to obtain from mutation. Symptoms with level 0 or below never generate randomly.
    /// </summary>
    [DataField]
    public int Level;

    /// <summary>
    /// How dangerous this symptom is. Only non-neutered symptoms count towards the virus's severity.
    /// </summary>
    [DataField]
    public int Severity;

    /// <summary>
    /// Seconds between activations.
    /// </summary>
    [DataField]
    public float Delay = 1f;

    /// <summary>
    /// The delay varies by this fraction up and down.
    /// </summary>
    [DataField]
    public float DelayVariation = 0.25f;

    /// <summary>
    /// Base percent chance of warning messages being shown.
    /// </summary>
    [DataField]
    public float MessageChance = 10f;

    /// <summary>
    /// Reagent which, while present in the host's bloodstream, remedies this symptom.
    /// Null for symptoms that can't be remedied.
    /// </summary>
    [DataField]
    public ProtoId<ReagentPrototype>? Cure;

    /// <summary>
    /// Colour of the cure in the PanD.E.M.I.C. UI, a rough indicator of how hard the cure is to obtain.
    /// </summary>
    [DataField]
    public Color CureColor = Color.LimeGreen;

    /// <summary>
    /// Organ the host needs for this symptom to have any effect.
    /// </summary>
    [DataField]
    public VirusOrgan? RequiredOrgan;

    /// <summary>
    /// Whether this symptom can appear from mutating a virus.
    /// </summary>
    [DataField]
    public bool NaturallyOccurring = true;

    /// <summary>
    /// If true, recovering from a virus with this symptom doesn't grant resistance to the symptom.
    /// </summary>
    [DataField]
    public bool ImmunityProof;

    /// <summary>
    /// Symptom is neutered as soon as it is added to a virus. Used for stat-only symptoms.
    /// </summary>
    [DataField]
    public bool NeuterOnAdd;

    /// <summary>
    /// The virus keeps processing in dead hosts and can infect the dead (Necrotic Metabolism).
    /// </summary>
    [DataField]
    public bool ProcessDead;

    /// <summary>
    /// The virus can infect inorganic hosts (Inorganic Biology).
    /// </summary>
    [DataField]
    public bool Inorganic;

    [DataField]
    public List<VirusThreshold> Thresholds = new();

    /// <summary>
    /// What the symptom actually does.
    /// </summary>
    [DataField]
    public VirusSymptomBehavior? Behavior;
}

/// <summary>
/// A threshold effect, applied when the symptom starts if the virus's stat is high enough.
/// </summary>
[DataDefinition]
public sealed partial class VirusThreshold
{
    [DataField(required: true)]
    public VirusStat Stat;

    [DataField(required: true)]
    public int Value;

    [DataField(required: true)]
    public LocId Desc;

    /// <summary>
    /// Sets the symptom's power.
    /// </summary>
    [DataField]
    public float? Power;

    /// <summary>
    /// Sets the symptom's delay, in seconds.
    /// </summary>
    [DataField]
    public float? Delay;

    [DataField]
    public float? DelayVariation;

    [DataField]
    public float? MessageChance;

    /// <summary>
    /// Flags to set on the symptom, read by its behaviour.
    /// </summary>
    [DataField]
    public List<string> Flags = new();

    /// <summary>
    /// If true, this threshold is only listed and its effect is handled entirely in code.
    /// </summary>
    [DataField]
    public bool DescriptionOnly;
}

[Serializable, NetSerializable]
public enum VirusStat : byte
{
    Resistance,
    Stealth,
    StageSpeed,
    Transmission,
    Severity,
}

[Serializable, NetSerializable]
public enum VirusOrgan : byte
{
    Lungs,
    Stomach,
    Heart,
    Liver,
    Eyes,
    Ears,
}
