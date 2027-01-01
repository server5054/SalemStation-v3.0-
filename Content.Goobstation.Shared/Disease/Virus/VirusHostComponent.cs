// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// An entity that can catch /tg/-style viruses.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VirusHostComponent : Component
{
    /// <summary>
    /// Ids of viruses this host is immune to, from recovering or vaccines.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> Resistances = new();

    /// <summary>
    /// Symptoms this host has recovered from. Those symptoms fire less often against this host,
    /// and the host recovers faster from viruses that have them.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> SymptomResistances = new();

    /// <summary>
    /// Species-level immunity to viruses.
    /// </summary>
    [DataField]
    public bool VirusImmune;

    /// <summary>
    /// Whether this host is inorganic (robotic or mineral), needing Inorganic Biology to infect.
    /// </summary>
    [DataField]
    public bool Inorganic;

    /// <summary>
    /// Whether this host is undead, needing Necrotic Metabolism to infect.
    /// </summary>
    [DataField]
    public bool Undead;
}

/// <summary>
/// Makes the face of the entity unrecognisable. Added by the Disfiguration symptom.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VirusDisfiguredComponent : Component;
