// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// A transferable description of a virus: enough to recreate it in a new host,
/// in a blood sample or in a culture bottle.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class VirusStrain : IEquatable<VirusStrain>
{
    /// <summary>
    /// For simple (non-engineered) diseases, the disease entity prototype. Null for advanced viruses.
    /// </summary>
    [DataField]
    public EntProtoId? Preset;

    /// <summary>
    /// Symptoms of an advanced virus.
    /// </summary>
    [DataField]
    public List<VirusSymptomEntry> Symptoms = new();

    /// <summary>
    /// If false, the virus can't be changed by virology.
    /// </summary>
    [DataField]
    public bool Mutable = true;

    public VirusStrain()
    {
    }

    public VirusStrain(VirusStrain other)
    {
        Preset = other.Preset;
        Mutable = other.Mutable;
        Symptoms = other.Symptoms.Select(s => new VirusSymptomEntry(s.Id, s.Neutered)).ToList();
    }

    public bool Advanced => Preset == null;

    /// <summary>
    /// The unique id of this virus. Viruses with the same id are the same virus.
    /// Symptom order doesn't matter, neutered symptoms are distinct from their active form.
    /// </summary>
    public string GetId()
    {
        if (Preset != null)
            return Preset.Value.Id;

        var ids = Symptoms.Select(s => s.Neutered ? s.Id + "~n" : s.Id.ToString()).ToList();
        ids.Sort(StringComparer.Ordinal);
        return "adv:" + string.Join(":", ids);
    }

    public bool HasSymptom(ProtoId<VirusSymptomPrototype> id)
    {
        foreach (var symptom in Symptoms)
        {
            if (symptom.Id == id)
                return true;
        }

        return false;
    }

    public bool Equals(VirusStrain? other)
    {
        return other != null && GetId() == other.GetId() && Mutable == other.Mutable;
    }

    public override bool Equals(object? obj) => obj is VirusStrain other && Equals(other);

    public override int GetHashCode() => GetId().GetHashCode();
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class VirusSymptomEntry
{
    [DataField(required: true)]
    public ProtoId<VirusSymptomPrototype> Id;

    [DataField]
    public bool Neutered;

    public VirusSymptomEntry()
    {
    }

    public VirusSymptomEntry(ProtoId<VirusSymptomPrototype> id, bool neutered = false)
    {
        Id = id;
        Neutered = neutered;
    }
}

/// <summary>
/// Viruses carried by a reagent, usually blood.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VirusData : ReagentData
{
    [DataField]
    public List<VirusStrain> Viruses = new();

    public override ReagentData Clone()
    {
        return new VirusData { Viruses = Viruses.Select(v => new VirusStrain(v)).ToList() };
    }

    public override bool Equals(ReagentData? other)
    {
        if (other is not VirusData data || data.Viruses.Count != Viruses.Count)
            return false;

        foreach (var virus in Viruses)
        {
            if (!data.Viruses.Contains(virus))
                return false;
        }

        return true;
    }

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var id in Viruses.Select(v => v.GetId()).OrderBy(i => i, StringComparer.Ordinal))
            hash = HashCode.Combine(hash, id);
        return hash;
    }

    public override string ToString(string prototype)
    {
        return $"{prototype}:{nameof(VirusData)}:[{string.Join(", ", Viruses.Select(v => v.GetId()))}]";
    }
}

/// <summary>
/// Antibodies in the blood of someone who recovered from viruses.
/// The PanD.E.M.I.C. turns these into vaccines, and injecting the blood temporarily fights the virus.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class AntibodyData : ReagentData
{
    [DataField]
    public HashSet<string> Resistances = new();

    public override ReagentData Clone()
    {
        return new AntibodyData { Resistances = new HashSet<string>(Resistances) };
    }

    public override bool Equals(ReagentData? other)
    {
        return other is AntibodyData data && data.Resistances.SetEquals(Resistances);
    }

    public override int GetHashCode()
    {
        var hash = 23;
        foreach (var id in Resistances.OrderBy(i => i, StringComparer.Ordinal))
            hash = HashCode.Combine(hash, id);
        return hash;
    }
}

/// <summary>
/// Which virus a vaccine reagent protects against.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VaccineData : ReagentData
{
    [DataField]
    public HashSet<string> Resistances = new();

    public override ReagentData Clone()
    {
        return new VaccineData { Resistances = new HashSet<string>(Resistances) };
    }

    public override bool Equals(ReagentData? other)
    {
        return other is VaccineData data && data.Resistances.SetEquals(Resistances);
    }

    public override int GetHashCode()
    {
        var hash = 29;
        foreach (var id in Resistances.OrderBy(i => i, StringComparer.Ordinal))
            hash = HashCode.Combine(hash, id);
        return hash;
    }
}
