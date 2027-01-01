// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Maths.FixedPoint;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// What a symptom (or a simple disease) does. Only ever run on the server.
/// </summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class VirusSymptomBehavior
{
    /// <summary>
    /// Called when the virus starts acting in a host, and whenever the virus changes.
    /// Thresholds have already been applied to the state.
    /// </summary>
    public virtual void Start(VirusSymptomArgs args)
    {
    }

    /// <summary>
    /// Called whenever the symptom activates.
    /// </summary>
    public virtual void Activate(VirusSymptomArgs args)
    {
    }

    public virtual void StageChanged(VirusSymptomArgs args)
    {
    }

    /// <summary>
    /// Called when the virus is cured or the symptom is removed. Undo anything persistent here.
    /// </summary>
    public virtual void End(VirusSymptomArgs args)
    {
    }
}

public readonly record struct VirusSymptomArgs(
    EntityUid Host,
    Entity<VirusComponent> Virus,
    VirusSymptomState State,
    IEntityManager EntityManager,
    SharedVirusSystem System,
    IRobustRandom Random)
{
    public int Stage => Virus.Comp.Stage;

    public float Power => State.Power;

    /// <summary>
    /// Percent chance.
    /// </summary>
    public bool Prob(float percent) => Random.Prob(Math.Clamp(percent / 100f, 0f, 1f));

    public bool HasFlag(string flag) => State.HasFlag(flag);

    public T Sys<T>() where T : IEntitySystem => EntityManager.System<T>();
}

/// <summary>
/// Generic, data-driven symptom: a list of actions gated by stage, chance and threshold flags.
/// </summary>
public partial class StagedSymptom : VirusSymptomBehavior
{
    [DataField]
    public List<VirusStageAction> Actions = new();

    /// <summary>
    /// Components given to the host while the stage and flags match.
    /// </summary>
    [DataField]
    public List<VirusStageComponents> Components = new();

    public override void Activate(VirusSymptomArgs args)
    {
        foreach (var action in Actions)
        {
            if (!action.Matches(args))
                continue;

            var chance = action.UseMessageChance ? args.State.MessageChance : action.Chance;
            if (chance < 100f && !args.Prob(chance))
                continue;

            args.System.RunStageAction(args, action);

            // cured or replaced by the action
            if (action.Stop || !args.Virus.Comp.Processing)
                break;
        }
    }

    public override void StageChanged(VirusSymptomArgs args)
    {
        foreach (var entry in Components)
        {
            var active = args.Stage >= entry.MinStage
                         && args.Stage <= entry.MaxStage
                         && VirusStageAction.FlagsMatch(args, entry.RequireFlags, entry.ExcludeFlags);
            args.System.SetSymptomComponents(args, entry.Components, active);
        }
    }

    public override void End(VirusSymptomArgs args)
    {
        foreach (var entry in Components)
        {
            args.System.SetSymptomComponents(args, entry.Components, false);
        }
    }
}

[DataDefinition]
public sealed partial class VirusStageAction
{
    [DataField]
    public int MinStage = 1;

    [DataField]
    public int MaxStage = 99;

    /// <summary>
    /// Percent chance for this action to happen when the symptom activates.
    /// </summary>
    [DataField]
    public float Chance = 100f;

    /// <summary>
    /// Use the symptom's message chance instead of <see cref="Chance"/>.
    /// </summary>
    [DataField]
    public bool UseMessageChance;

    [DataField]
    public List<string> RequireFlags = new();

    [DataField]
    public List<string> ExcludeFlags = new();

    /// <summary>
    /// Only run when the power is at least this.
    /// </summary>
    [DataField]
    public float MinPower;

    /// <summary>
    /// Only run when the host is (not) on fire / wet etc. is handled by custom behaviours; this checks the host is alive.
    /// </summary>
    [DataField]
    public bool RequireAlive;

    /// <summary>
    /// A message shown only to the host, one picked at random.
    /// </summary>
    [DataField]
    public List<LocId> Messages = new();

    [DataField]
    public PopupType PopupType = PopupType.SmallCaution;

    /// <summary>
    /// A message shown to everyone around, one picked at random. Gets the host as "target".
    /// </summary>
    [DataField]
    public List<LocId> OthersMessages = new();

    [DataField]
    public ProtoId<EmotePrototype>? Emote;

    /// <summary>
    /// Range of an airborne spread from the host, if any.
    /// </summary>
    [DataField]
    public float? SpreadRange;

    /// <summary>
    /// Only spread to those the host is facing.
    /// </summary>
    [DataField]
    public bool SpreadFacing;

    /// <summary>
    /// Range of the airborne spread when the threshold flag "spreadBoost" is set.
    /// </summary>
    [DataField]
    public float? BoostedSpreadRange;

    /// <summary>
    /// Entity effects applied to the host.
    /// </summary>
    [DataField]
    public List<EntityEffect> Effects = new();

    /// <summary>
    /// Multiply effect strength by the symptom's power.
    /// </summary>
    [DataField]
    public bool ScaleByPower = true;

    /// <summary>
    /// Effect strength is also multiplied by a random number in this range.
    /// </summary>
    [DataField]
    public Vector2? RandomScale;

    /// <summary>
    /// Reagents put into the host's bloodstream, multiplied by power if <see cref="ScaleByPower"/>.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> AddReagents = new();

    /// <summary>
    /// Reagents removed from the host's bloodstream.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> RemoveReagents = new();

    /// <summary>
    /// Change to the host's hunger.
    /// </summary>
    [DataField]
    public float Hunger;

    [DataField]
    public float Thirst;

    /// <summary>
    /// Components given to the host for <see cref="TempDuration"/> seconds.
    /// </summary>
    [DataField]
    public ComponentRegistry? TempComponents;

    [DataField]
    public float TempDuration = 30f;

    /// <summary>
    /// Drop tiny items in the active hand.
    /// </summary>
    [DataField]
    public bool DropTinyItems;

    /// <summary>
    /// Throw the host backwards this many tiles (random up to this).
    /// </summary>
    [DataField]
    public float ThrowBackwards;

    /// <summary>
    /// Extra emotes played afterwards, one second apart.
    /// </summary>
    [DataField]
    public int RepeatEmote;

    /// <summary>
    /// Only run while the host is asleep, like resting off a cold.
    /// </summary>
    [DataField]
    public bool RequireSleeping;

    /// <summary>
    /// Lower the virus's stage by one.
    /// </summary>
    [DataField]
    public bool ReduceStage;

    /// <summary>
    /// Cure the virus, giving the host resistance to it.
    /// </summary>
    [DataField]
    public bool Cure;

    /// <summary>
    /// Turns into this simple disease: infects the host with it and removes this virus.
    /// </summary>
    [DataField]
    public EntProtoId? InfectWith;

    /// <summary>
    /// Stop processing further actions if this one ran.
    /// </summary>
    [DataField]
    public bool Stop;

    public bool Matches(VirusSymptomArgs args)
    {
        if (args.Stage < MinStage || args.Stage > MaxStage)
            return false;

        if (args.Power < MinPower)
            return false;

        if (RequireSleeping && !args.System.IsSleeping(args.Host))
            return false;

        return FlagsMatch(args, RequireFlags, ExcludeFlags);
    }

    public static bool FlagsMatch(VirusSymptomArgs args, List<string> require, List<string> exclude)
    {
        foreach (var flag in require)
        {
            if (!args.HasFlag(flag))
                return false;
        }

        foreach (var flag in exclude)
        {
            if (args.HasFlag(flag))
                return false;
        }

        return true;
    }
}

[DataDefinition]
public sealed partial class VirusStageComponents
{
    [DataField]
    public int MinStage = 1;

    [DataField]
    public int MaxStage = 99;

    [DataField]
    public List<string> RequireFlags = new();

    [DataField]
    public List<string> ExcludeFlags = new();

    [DataField(required: true)]
    public ComponentRegistry Components = new();
}
