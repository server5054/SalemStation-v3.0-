// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Reagent;
using Content.Goobstation.Maths.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// Fever and Chills: sets a persistent offset to the host's normal body temperature, scaled by stage.
/// Flag "unsafe" lets the offset go past safe limits.
/// </summary>
public sealed partial class BodyTemperatureSymptom : StagedSymptom
{
    [DataField(required: true)]
    public string Key = "fever";

    /// <summary>
    /// Kelvin per stage per power. Negative for chills.
    /// </summary>
    [DataField]
    public float PerStage = 6f;

    public override void Activate(VirusSymptomArgs args)
    {
        base.Activate(args);
        Apply(args);
    }

    public override void StageChanged(VirusSymptomArgs args)
    {
        base.StageChanged(args);
        Apply(args);
    }

    public override void End(VirusSymptomArgs args)
    {
        base.End(args);
        args.System.SetTemperatureOffset(args.Host, Key, 0f);
    }

    private void Apply(VirusSymptomArgs args)
    {
        var offset = PerStage * args.Power * args.Stage;
        if (!args.HasFlag("unsafe"))
        {
            var (cold, heat) = args.System.GetSafeTemperatureOffsets(args.Host);
            offset = offset > 0 ? MathF.Min(offset, MathF.Max(heat - 5f, 0f)) : MathF.Max(offset, MathF.Min(cold + 5f, 0f));
        }

        args.System.SetTemperatureOffset(args.Host, Key, offset);
    }
}

/// <summary>
/// Thermoregulation: pulls body temperature back to normal.
/// </summary>
public sealed partial class ThermoregulationSymptom : VirusSymptomBehavior
{
    [DataField]
    public LocId WarmMessage = "virus-thermoregulation-warmth";

    [DataField]
    public LocId ChillMessage = "virus-thermoregulation-chill";

    public override void Activate(VirusSymptomArgs args)
    {
        if (args.Stage < 3)
            return;

        var stagePower = args.Stage == 3 ? args.Power * 5f : args.Power * 10f;
        var difference = args.System.RegulateTemperature(args.Host, stagePower);
        var (cold, heat) = args.System.GetSafeTemperatureOffsets(args.Host);
        if (-difference <= cold || -difference >= heat)
            args.System.PopupHost(args.Host, difference > 0 ? WarmMessage : ChillMessage, PopupType.Small);
    }
}

/// <summary>
/// Base of the healing symptoms: at stages 4 and 5, heals when <see cref="CanHeal"/> says so.
/// </summary>
public abstract partial class HealSymptom : VirusSymptomBehavior
{
    [DataField]
    public LocId? PassiveMessage;

    public override void Activate(VirusSymptomArgs args)
    {
        if (args.Stage < 4)
            return;

        var effectiveness = CanHeal(args);
        if (effectiveness <= 0f)
        {
            if (PassiveMessage != null && args.Prob(2) && PassiveCondition(args))
                args.System.PopupHost(args.Host, PassiveMessage.Value, PopupType.Small);
            return;
        }

        Heal(args, effectiveness);
    }

    protected virtual float CanHeal(VirusSymptomArgs args) => args.Power;

    protected abstract void Heal(VirusSymptomArgs args, float power);

    protected virtual bool PassiveCondition(VirusSymptomArgs args)
    {
        return args.System.GetDamage(args.Host, "Brute") > 0 || args.System.GetDamage(args.Host, "Burn") > 0;
    }

    protected static void Tell(VirusSymptomArgs args, LocId message, float chance)
    {
        if (args.Prob(chance))
            args.System.PopupHost(args.Host, message, PopupType.Small);
    }
}

/// <summary>
/// Starlight Condensation: heals near space, best against toxins.
/// </summary>
public sealed partial class StarlightHealSymptom : HealSymptom
{
    protected override float CanHeal(VirusSymptomArgs args)
    {
        var penalty = args.HasFlag("noPenalty") ? 1f : 0.3f;
        return args.Power * args.System.StarlightExposure(args.Host, penalty);
    }

    protected override void Heal(VirusSymptomArgs args, float power)
    {
        if (args.System.GetDamage(args.Host, "Toxin") > 0)
            Tell(args, "virus-heal-starlight", 5);
        args.System.HealHost(args.Host, power, power, 4 * power);
    }

    protected override bool PassiveCondition(VirusSymptomArgs args)
    {
        return base.PassiveCondition(args) || args.System.GetDamage(args.Host, "Toxin") > 0;
    }
}

/// <summary>
/// Toxolysis: purges every chemical from the bloodstream. Flag "nourish" turns them into nutrition.
/// </summary>
public sealed partial class ToxolysisSymptom : HealSymptom
{
    protected override void Heal(VirusSymptomArgs args, float power)
    {
        var removed = args.System.PurgeChemicals(args.Host, FixedPoint2.New(power));
        if (removed <= 0)
            return;

        if (args.HasFlag("nourish"))
            args.System.ModifyNutrition(args.Host, 0.3f * removed.Float(), 0f);

        Tell(args, "virus-heal-toxolysis", 2);
    }

    protected override bool PassiveCondition(VirusSymptomArgs args) => false;
}

/// <summary>
/// Metabolic Boost: doubles (triples with flag "triple") metabolism, at the cost of hunger.
/// </summary>
public sealed partial class MetabolicBoostSymptom : HealSymptom
{
    protected override void Heal(VirusSymptomArgs args, float power)
    {
        args.System.SetMetabolismBoost(args.Host, args.HasFlag("triple") ? 3f : 2f);
        var lost = args.HasFlag("reducedHunger") ? 4f : 9f;
        args.System.ModifyNutrition(args.Host, -lost * 0.2f, 0f);
        Tell(args, "virus-heal-metabolism", 2);
    }

    public override void StageChanged(VirusSymptomArgs args)
    {
        if (args.Stage < 4)
            args.System.SetMetabolismBoost(args.Host, 1f);
    }

    public override void End(VirusSymptomArgs args)
    {
        args.System.SetMetabolismBoost(args.Host, 1f);
    }

    protected override bool PassiveCondition(VirusSymptomArgs args) => false;
}

/// <summary>
/// Nocturnal Regeneration: heals in the dark, better against brute.
/// </summary>
public sealed partial class DarknessHealSymptom : HealSymptom
{
    protected override float CanHeal(VirusSymptomArgs args)
    {
        return args.System.InDarkness(args.Host) ? args.Power : 0f;
    }

    protected override void Heal(VirusSymptomArgs args, float power)
    {
        var heal = 2 * power;
        if (args.System.HealHost(args.Host, heal, heal * 0.5f))
            Tell(args, "virus-heal-darkness", 5);
    }
}

/// <summary>
/// Regenerative Coma: falls into a coma when badly hurt and heals rapidly while unconscious.
/// </summary>
public sealed partial class ComaHealSymptom : HealSymptom
{
    private const string ComaTimer = "coma";

    protected override float CanHeal(VirusSymptomArgs args)
    {
        var host = args.Host;
        if (args.State.Timers.TryGetValue(ComaTimer, out var end))
        {
            if (args.System.CurTime < end)
                return args.Power;

            args.State.Timers.Remove(ComaTimer);
            args.System.WakeUp(host);
        }

        if (args.System.IsCritical(host))
            return args.Power * 0.9f;

        if (args.System.IsSleeping(host))
            return args.Power * 0.25f;

        if (args.System.InjuryFraction(host) >= 0.7f)
        {
            args.System.PopupHost(host, "virus-heal-coma-start", PopupType.MediumCaution);
            args.State.Timers[ComaTimer] = args.System.CurTime + TimeSpan.FromSeconds(30);
            args.System.ForceSleep(host, TimeSpan.FromSeconds(30));
            if (args.HasFlag("deathgasp"))
                args.System.PopupOthers(host, "virus-heal-coma-deathgasp", PopupType.Medium);
            return args.Power;
        }

        return 0f;
    }

    protected override void Heal(VirusSymptomArgs args, float power)
    {
        var heal = 4 * power;
        args.System.HealHost(args.Host, heal, heal);

        if (args.State.Timers.ContainsKey(ComaTimer) && args.System.InjuryFraction(args.Host) <= 0f)
        {
            args.State.Timers.Remove(ComaTimer);
            args.System.WakeUp(args.Host);
        }
    }

    public override void End(VirusSymptomArgs args)
    {
        if (args.State.Timers.Remove(ComaTimer))
            args.System.WakeUp(args.Host);
    }

    protected override bool PassiveCondition(VirusSymptomArgs args)
    {
        return args.System.InjuryFraction(args.Host) > 0.3f;
    }
}

/// <summary>
/// Tissue Hydration: heals using water on or in the body, better against burns.
/// </summary>
public sealed partial class WaterHealSymptom : HealSymptom
{
    [DataField]
    public ProtoId<ReagentPrototype> Water = "Water";

    [DataField]
    public ProtoId<ReagentPrototype> HolyWater = "Holywater";

    protected override float CanHeal(VirusSymptomArgs args)
    {
        var absorption = args.HasFlag("efficient") ? 0.25f : 1f;
        var result = 0f;
        var stacks = args.System.GetFireStacks(args.Host);
        if (stacks < 0)
        {
            args.System.AdjustFireStacks(args.Host, MathF.Min(absorption, -stacks), false);
            result += args.Power;
        }

        if (args.System.HasReagent(args.Host, HolyWater))
        {
            args.System.RemoveReagent(args.Host, HolyWater, FixedPoint2.New(0.5f * absorption));
            result += args.Power * 0.75f;
        }
        else if (args.System.HasReagent(args.Host, Water))
        {
            args.System.RemoveReagent(args.Host, Water, FixedPoint2.New(0.5f * absorption));
            result += args.Power * 0.5f;
        }

        return result;
    }

    protected override void Heal(VirusSymptomArgs args, float power)
    {
        var heal = 2 * power;
        if (args.System.HealHost(args.Host, heal * 0.5f, heal))
            Tell(args, "virus-heal-water", 5);
    }
}

/// <summary>
/// Plasma Fixation: heals using plasma in the air or blood and stabilizes temperature.
/// </summary>
public sealed partial class PlasmaHealSymptom : HealSymptom
{
    protected override float CanHeal(VirusSymptomArgs args)
    {
        return args.Power * args.System.PlasmaExposure(args.Host);
    }

    protected override void Heal(VirusSymptomArgs args, float power)
    {
        var heal = 4 * power;
        Tell(args, "virus-heal-plasma", 5);
        var rate = args.HasFlag("fastTemperature") ? 4f : 1f;
        args.System.RegulateTemperature(args.Host, 20 * rate);
        if (args.System.HealHost(args.Host, heal, heal, heal))
            Tell(args, "virus-heal-plasma-wounds", 5);
    }
}

/// <summary>
/// Radioactive Resonance: heals while irradiated.
/// </summary>
public sealed partial class RadiationHealSymptom : HealSymptom
{
    protected override float CanHeal(VirusSymptomArgs args)
    {
        return args.System.IsIrradiated(args.Host) ? args.Power : 0f;
    }

    protected override void Heal(VirusSymptomArgs args, float power)
    {
        if (args.System.HealHost(args.Host, power, power, 2 * power))
            Tell(args, "virus-heal-radiation", 4);
    }
}

/// <summary>
/// Aggressive Healing: heals more the more severe the virus is.
/// </summary>
public sealed partial class AggressiveHealSymptom : HealSymptom
{
    protected override float CanHeal(VirusSymptomArgs args)
    {
        return args.Power + args.Virus.Comp.SeverityValue * 0.25f;
    }

    protected override void Heal(VirusSymptomArgs args, float power)
    {
        args.System.HealHost(args.Host, power, power);
    }
}

/// <summary>
/// Mutated Regeneration: hosts here have stable genetics, so it heals by its power alone.
/// </summary>
public sealed partial class GeneticHealSymptom : HealSymptom
{
    protected override void Heal(VirusSymptomArgs args, float power)
    {
        if (args.System.HealHost(args.Host, power, power))
            Tell(args, power >= 3 ? "virus-heal-genetic-fast" : "virus-heal-genetic-slow", 5);
    }
}

/// <summary>
/// Facial Hypertrichosis, Alopecia, Polyvitiligo and Eternal Youth.
/// </summary>
public sealed partial class AppearanceSymptom : StagedSymptom
{
    [DataField(required: true)]
    public VirusAppearanceMode Mode;

    public override void Activate(VirusSymptomArgs args)
    {
        base.Activate(args);

        switch (Mode)
        {
            case VirusAppearanceMode.Beard:
                args.System.ChangeAppearance(args, VirusAppearanceChange.Beard);
                break;
            case VirusAppearanceMode.Alopecia:
                if (args.Stage is 3 or 4)
                    args.System.ChangeAppearance(args, VirusAppearanceChange.Balding);
                else if (args.Stage >= 5)
                    args.System.ChangeAppearance(args, VirusAppearanceChange.Bald);
                break;
            case VirusAppearanceMode.Polyvitiligo:
                if (args.Stage >= 5)
                    args.System.ChangeAppearance(args, VirusAppearanceChange.RandomSkinColor);
                break;
            case VirusAppearanceMode.Youth:
                args.System.ChangeAppearance(args, VirusAppearanceChange.Youth);
                break;
        }
    }
}

public enum VirusAppearanceMode : byte
{
    Beard,
    Alopecia,
    Polyvitiligo,
    Youth,
}

/// <summary>
/// Voice Change: the host's voice becomes someone else's at stage 5. Flag "scramble" also scrambles their speech.
/// </summary>
public sealed partial class VoiceChangeSymptom : StagedSymptom
{
    [DataField]
    public EntProtoId ScrambleEffect = "StatusEffectScrambled";

    public override void Activate(VirusSymptomArgs args)
    {
        base.Activate(args);
        if (args.Stage < 5)
            return;

        args.System.SetVoiceOverride(args.Host, args.System.RandomName(args.Host));
    }

    public override void StageChanged(VirusSymptomArgs args)
    {
        base.StageChanged(args);
        if (args.Stage < 5)
            args.System.SetVoiceOverride(args.Host, null);
    }

    public override void End(VirusSymptomArgs args)
    {
        base.End(args);
        args.System.SetVoiceOverride(args.Host, null);
    }
}

/// <summary>
/// Dormant DNA Activator: gives the host random "mutations" (component sets) at stages 4 and 5,
/// undone on cure unless the "noReset" flag is set. Flag "negativeOnly" only picks from <see cref="Negative"/>.
/// </summary>
public sealed partial class MutationSymptom : VirusSymptomBehavior
{
    [DataField]
    public List<ComponentRegistry> Positive = new();

    [DataField]
    public List<ComponentRegistry> Negative = new();

    [DataField]
    public List<LocId> Messages = new();

    public override void Activate(VirusSymptomArgs args)
    {
        if (args.Stage < 4)
            return;

        if (Messages.Count > 0)
            args.System.PopupHost(args.Host, args.Random.Pick(Messages));

        var pool = new List<ComponentRegistry>(Negative);
        if (!args.HasFlag("negativeOnly"))
            pool.AddRange(Positive);

        if (pool.Count == 0)
            return;

        args.System.SetSymptomComponents(args, args.Random.Pick(pool), true);
    }

    public override void End(VirusSymptomArgs args)
    {
        if (args.HasFlag("noReset"))
        {
            args.State.AddedComponents.Clear();
            return;
        }

        foreach (var registry in Positive)
            args.System.SetSymptomComponents(args, registry, false);
        foreach (var registry in Negative)
            args.System.SetSymptomComponents(args, registry, false);
    }
}

/// <summary>
/// Alkali Perspiration: sweat that bursts into flames, and explodes when the host is wet.
/// </summary>
public sealed partial class AlkaliSymptom : VirusSymptomBehavior
{
    [DataField]
    public ProtoId<ReagentPrototype> ChlorineTrifluoride = "ChlorineTrifluoride";

    [DataField]
    public ProtoId<ReagentPrototype> Napalm = "Napalm";

    public override void Activate(VirusSymptomArgs args)
    {
        var host = args.Host;
        switch (args.Stage)
        {
            case 3:
                if (args.Prob(args.State.MessageChance))
                    args.System.PopupHost(host, args.Random.Pick(new LocId[] { "virus-alkali-1", "virus-alkali-2", "virus-alkali-3" }));
                break;
            case >= 4:
                if (args.System.GetFireStacks(host) < 0)
                {
                    args.System.PopupOthers(host, "virus-alkali-sizzle", PopupType.MediumCaution);
                    args.System.Explode(host, args.HasFlag("bigBoom") ? 20f : 8f);
                }

                var stage5 = args.Stage >= 5;
                var stacks = (stage5 ? 8f : 6f) * args.Power;
                args.System.AdjustFireStacks(host, stacks, true);
                args.System.HealHost(host, 0f, stage5 ? -stacks : -stacks / 2f);
                if (args.HasFlag("chems"))
                {
                    args.System.AddReagent(host, ChlorineTrifluoride, FixedPoint2.New((stage5 ? 4 : 2) * args.Power));
                    if (stage5)
                        args.System.AddReagent(host, Napalm, FixedPoint2.New(4 * args.Power));
                }

                args.System.PopupHost(host, stage5 ? "virus-alkali-inferno" : "virus-alkali-flames", PopupType.LargeCaution);
                args.System.RunStageAction(args, new VirusStageAction { Emote = "Scream" });
                break;
        }
    }
}
