// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// Fills a container with blood carrying a virus when it spawns. Used for virus culture bottles.
/// </summary>
[RegisterComponent]
public sealed partial class VirusCultureComponent : Component
{
    /// <summary>
    /// The virus. Ignored if <see cref="RandomSymptoms"/> is above zero.
    /// </summary>
    [DataField]
    public VirusStrain? Strain;

    /// <summary>
    /// Makes a random advanced virus with this many symptoms instead.
    /// </summary>
    [DataField]
    public int RandomSymptoms;

    [DataField]
    public int MinLevel = 1;

    [DataField]
    public int MaxLevel = 6;

    /// <summary>
    /// Names the advanced virus, like the PanD.E.M.I.C. would. Random viruses get a sample number if this is empty.
    /// </summary>
    [DataField]
    public LocId? VirusName;

    [DataField]
    public string Solution = "drink";

    [DataField]
    public ProtoId<ReagentPrototype> Reagent = "Blood";

    [DataField]
    public float Amount = 20f;
}
