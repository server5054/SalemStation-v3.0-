// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// Properties of an advanced virus, derived from its symptoms the same way /tg/station does.
/// </summary>
public readonly record struct VirusProperties(
    int Resistance,
    int Stealth,
    int StageSpeed,
    int Transmission,
    int SeverityValue,
    VirusSeverity Severity,
    VirusSpreadFlags Spread,
    float SpreadingModifier,
    float CureChance,
    float StageProb,
    bool Hidden,
    bool ProcessDead,
    bool Inorganic,
    List<ProtoId<ReagentPrototype>> Cures);

public abstract partial class SharedVirusSystem
{
    [Dependency] protected IPrototypeManager Proto = default!;

    public VirusProperties GetProperties(VirusStrain strain)
    {
        int resistance = 0, stealth = 0, speed = 0, transmission = 0;
        var severitySum = 0;
        var anySeverity = false;
        var processDead = false;
        var inorganic = false;
        var cures = new List<ProtoId<ReagentPrototype>>();

        foreach (var entry in strain.Symptoms)
        {
            if (!Proto.TryIndex(entry.Id, out var symptom))
                continue;

            resistance += symptom.Resistance;
            stealth += symptom.Stealth;
            speed += symptom.StageSpeed;
            transmission += symptom.Transmission;

            if (symptom.Cure is { } cure && !cures.Contains(cure))
                cures.Add(cure);

            if (entry.Neutered)
                continue;

            processDead |= symptom.ProcessDead;
            inorganic |= symptom.Inorganic;
            if (symptom.Severity != 0)
            {
                anySeverity = true;
                severitySum += symptom.Severity;
            }
        }

        var severityValue = 0;
        if (anySeverity && severitySum > 0)
        {
            var calc = severitySum
                       + MathF.Round(resistance / 12f)
                       + MathF.Round(speed / 11f)
                       + MathF.Round(transmission / 8f);
            calc /= 2f;
            calc *= strain.Symptoms.Count / (float) SymptomLimit;
            severityValue = Math.Clamp((int) MathF.Round(calc), 1, 7);
        }

        var severity = severityValue switch
        {
            <= 0 => VirusSeverity.Positive,
            1 => VirusSeverity.Harmless,
            2 => VirusSeverity.Minor,
            3 => VirusSeverity.Medium,
            4 => VirusSeverity.Harmful,
            5 => VirusSeverity.Dangerous,
            _ => VirusSeverity.Biohazard,
        };

        var spread = VirusSpreadFlags.Blood;
        if (transmission >= 3)
            spread |= VirusSpreadFlags.Fluids;
        if (transmission >= 7)
            spread |= VirusSpreadFlags.Contact;
        if (transmission >= 11)
            spread |= VirusSpreadFlags.Airborne;

        var spreadingModifier = MathF.Max(MathF.Ceiling(0.4f * transmission), 1f);
        var cureChance = Math.Clamp(10f * MathF.Pow(0.94f, resistance), 3.5f, 12f);
        var stageProb = MathF.Max(0.2f * speed, 0f) + 1.5f;
        var hidden = severityValue > 0 && stealth >= severityValue;

        return new VirusProperties(resistance, stealth, speed, transmission, severityValue, severity, spread,
            spreadingModifier, cureChance, stageProb, hidden, processDead, inorganic, cures);
    }

    /// <summary>
    /// Whether the virus's stat meets a symptom threshold.
    /// </summary>
    public static bool MeetsThreshold(VirusComponent virus, VirusThreshold threshold)
    {
        var stat = threshold.Stat switch
        {
            VirusStat.Resistance => virus.Resistance,
            VirusStat.Stealth => virus.Stealth,
            VirusStat.StageSpeed => virus.StageSpeed,
            VirusStat.Transmission => virus.Transmission,
            VirusStat.Severity => virus.SeverityValue,
            _ => 0,
        };

        return threshold.Value >= 0 ? stat >= threshold.Value : stat <= threshold.Value;
    }

    public static bool MeetsThreshold(VirusProperties props, VirusThreshold threshold)
    {
        var stat = threshold.Stat switch
        {
            VirusStat.Resistance => props.Resistance,
            VirusStat.Stealth => props.Stealth,
            VirusStat.StageSpeed => props.StageSpeed,
            VirusStat.Transmission => props.Transmission,
            VirusStat.Severity => props.SeverityValue,
            _ => 0,
        };

        return threshold.Value >= 0 ? stat >= threshold.Value : stat <= threshold.Value;
    }
}
