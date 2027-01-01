// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// A reagent that changes advanced viruses in blood it is mixed with, using up one unit each time.
/// </summary>
[Prototype("virusMutagen")]
public sealed partial class VirusMutagenPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<ReagentPrototype> Reagent;

    [DataField]
    public VirusMutation Mutation = VirusMutation.Evolve;

    /// <summary>
    /// Lowest level of symptom this can add.
    /// </summary>
    [DataField]
    public int MinLevel = 1;

    /// <summary>
    /// Highest level of symptom this can add.
    /// </summary>
    [DataField]
    public int MaxLevel = 1;
}

public enum VirusMutation : byte
{
    /// <summary>
    /// Adds a random symptom.
    /// </summary>
    Evolve,

    /// <summary>
    /// Removes a random symptom.
    /// </summary>
    Devolve,

    /// <summary>
    /// Neuters a random symptom: it keeps its stats but does nothing.
    /// </summary>
    Neuter,
}
