// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Maths.FixedPoint;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// The parts of the virus system symptom behaviours can call. Implemented on the server, where viruses are processed.
/// </summary>
public abstract partial class SharedVirusSystem : EntitySystem
{
    public const int SymptomLimit = 6;

    public abstract void RunStageAction(VirusSymptomArgs args, VirusStageAction action);

    public abstract void SetSymptomComponents(VirusSymptomArgs args, ComponentRegistry components, bool active);

    /// <summary>
    /// Spreads the virus through the air to everyone in range.
    /// </summary>
    public abstract bool AirborneSpread(EntityUid host, Entity<VirusComponent> virus, float range, bool force = true, bool requireFacing = false);

    public abstract void PopupHost(EntityUid host, LocId message, PopupType type = PopupType.SmallCaution);

    public abstract void PopupOthers(EntityUid host, LocId message, PopupType type = PopupType.SmallCaution);

    /// <summary>
    /// Heals the host. Returns whether any damage was healed.
    /// </summary>
    public abstract bool HealHost(EntityUid host, float brute, float burn, float toxin = 0f, float oxy = 0f);

    public abstract float GetDamage(EntityUid host, string group);

    public abstract bool HasReagent(EntityUid host, ProtoId<ReagentPrototype> reagent, FixedPoint2? min = null);

    public abstract FixedPoint2 RemoveReagent(EntityUid host, ProtoId<ReagentPrototype> reagent, FixedPoint2 amount);

    /// <summary>
    /// Removes some of every non-blood chemical from the bloodstream. Returns the total removed.
    /// </summary>
    public abstract FixedPoint2 PurgeChemicals(EntityUid host, FixedPoint2 amountEach);

    public abstract void AddReagent(EntityUid host, ProtoId<ReagentPrototype> reagent, FixedPoint2 amount);

    /// <summary>
    /// Sets a persistent offset to the host's normal body temperature, like a fever. 0 removes it.
    /// </summary>
    public abstract void SetTemperatureOffset(EntityUid host, string key, float offset);

    /// <summary>
    /// Moves the host's body temperature towards normal by up to <paramref name="maxChange"/> kelvin.
    /// Returns the difference between normal and current temperature before the change.
    /// </summary>
    public abstract float RegulateTemperature(EntityUid host, float maxChange);

    /// <summary>
    /// Safe limits of the host's body temperature, relative to normal: (cold, heat).
    /// </summary>
    public abstract (float Cold, float Heat) GetSafeTemperatureOffsets(EntityUid host);

    public abstract void ModifyNutrition(EntityUid host, float hunger, float thirst);

    public abstract float GetFireStacks(EntityUid host);

    public abstract void AdjustFireStacks(EntityUid host, float stacks, bool ignite);

    public abstract void Explode(EntityUid host, float intensity);

    public abstract void SetVoiceOverride(EntityUid host, string? name);

    public abstract string RandomName(EntityUid host);

    /// <summary>
    /// Changes the host's appearance for the appearance symptoms.
    /// </summary>
    public abstract void ChangeAppearance(VirusSymptomArgs args, VirusAppearanceChange change);

    public abstract bool InDarkness(EntityUid host);

    /// <summary>
    /// 0 if the host can't see space, between the penalty and 1 depending on exposure otherwise.
    /// </summary>
    public abstract float StarlightExposure(EntityUid host, float nearSpacePenalty);

    public abstract float PlasmaExposure(EntityUid host);

    public abstract bool IsIrradiated(EntityUid host);

    public abstract void SetMetabolismBoost(EntityUid host, float multiplier);

    public abstract bool IsSleeping(EntityUid host);

    public abstract bool IsCritical(EntityUid host);

    /// <summary>
    /// Brute and burn damage of the host, as a fraction of the damage needed to go critical.
    /// </summary>
    public abstract float InjuryFraction(EntityUid host);

    public abstract void ForceSleep(EntityUid host, TimeSpan duration);

    public abstract void WakeUp(EntityUid host);

    public abstract TimeSpan CurTime { get; }
}

[Serializable]
public enum VirusAppearanceChange : byte
{
    Beard,
    Balding,
    Bald,
    RandomSkinColor,
    Youth,
}
