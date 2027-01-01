// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// The PanD.E.M.I.C. 2200: analyses viruses in a blood sample, makes virus cultures and vaccines, and names viruses.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class PandemicComponent : Component
{
    public const string BeakerSlotId = "beakerSlot";

    [DataField]
    public EntProtoId CultureBottle = "VirusCultureBottle";

    [DataField]
    public EntProtoId VaccineBottle = "VirusVaccineBottle";

    [DataField]
    public TimeSpan CultureCooldown = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan VaccineCooldown = TimeSpan.FromSeconds(20);

    [ViewVariables]
    public TimeSpan NextCulture;

    [ViewVariables]
    public TimeSpan NextVaccine;

    [DataField]
    public SoundSpecifier PrintSound = new SoundPathSpecifier("/Audio/Machines/machine_vend.ogg");
}

[Serializable, NetSerializable]
public enum PandemicUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class PandemicBoundUserInterfaceState : BoundUserInterfaceState
{
    public readonly bool HasBeaker;
    public readonly string? BeakerName;
    public readonly bool HasBlood;
    public readonly List<PandemicVirusInfo> Viruses;
    public readonly List<PandemicAntibodyInfo> Antibodies;
    public readonly bool CultureReady;
    public readonly bool VaccineReady;

    public PandemicBoundUserInterfaceState(bool hasBeaker, string? beakerName, bool hasBlood,
        List<PandemicVirusInfo> viruses, List<PandemicAntibodyInfo> antibodies, bool cultureReady, bool vaccineReady)
    {
        HasBeaker = hasBeaker;
        BeakerName = beakerName;
        HasBlood = hasBlood;
        Viruses = viruses;
        Antibodies = antibodies;
        CultureReady = cultureReady;
        VaccineReady = vaccineReady;
    }
}

[Serializable, NetSerializable]
public sealed class PandemicVirusInfo
{
    public int Index;
    public string Name = string.Empty;
    public bool Advanced;
    public bool CanRename;
    public string Agent = string.Empty;
    public string Description = string.Empty;
    public string Spread = string.Empty;
    public string Cure = string.Empty;
    public string Severity = string.Empty;
    public int Resistance;
    public int Stealth;
    public int StageSpeed;
    public int Transmission;
    public List<PandemicSymptomInfo> Symptoms = new();
}

[Serializable, NetSerializable]
public sealed class PandemicSymptomInfo
{
    public string Name = string.Empty;
    public string Description = string.Empty;
    public bool Neutered;
    public int Resistance;
    public int Stealth;
    public int StageSpeed;
    public int Transmission;
    public int Level;
    public string Cure = string.Empty;
    public Color CureColor = Color.White;
    public List<PandemicThresholdInfo> Thresholds = new();
}

[Serializable, NetSerializable]
public sealed class PandemicThresholdInfo
{
    public string Description = string.Empty;
    public bool Met;
}

[Serializable, NetSerializable]
public sealed class PandemicAntibodyInfo
{
    public string Id = string.Empty;
    public string Name = string.Empty;
}

[Serializable, NetSerializable]
public sealed class PandemicCreateCultureMessage(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

[Serializable, NetSerializable]
public sealed class PandemicCreateVaccineMessage(string id) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
}

[Serializable, NetSerializable]
public sealed class PandemicRenameMessage(int index, string name) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
    public readonly string Name = name;
}

[Serializable, NetSerializable]
public sealed class PandemicEjectMessage : BoundUserInterfaceMessage;
