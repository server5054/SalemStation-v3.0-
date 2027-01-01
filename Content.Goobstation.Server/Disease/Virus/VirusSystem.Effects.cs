// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Goobstation.Maths.FixedPoint;
using Content.Goobstation.Shared.Disease.Virus;
using Content.Goobstation.Shared.LightDetection.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Radiation.Components;
using Content.Server.Speech.Components;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Content.Shared.Throwing;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;

namespace Content.Goobstation.Server.Disease.Virus;

public sealed partial class VirusSystem
{
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private SharedTemperatureSystem _temperature = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private NamingSystem _naming = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private MapSystem _map = default!;

    public static readonly EntProtoId ForcedSleep = "StatusEffectForcedSleeping";

    private static readonly ProtoId<ReagentPrototype> PlasmaReagent = "Plasma";

    private static readonly string[] Beards =
    {
        "HumanFacialHairJensen",
        "HumanFacialHairFullbeard",
        "HumanFacialHairDwarf",
        "HumanFacialHairLongbeard",
    };

    private const string BaldingHair = "HumanHairBalding";

    /// <summary>
    /// Components symptoms gave for a while: host, component name, when to remove.
    /// </summary>
    private readonly List<(EntityUid Host, Type Type, TimeSpan End)> _tempComponents = new();

    /// <summary>
    /// Delayed repeated emotes.
    /// </summary>
    private readonly List<(EntityUid Host, string Emote, TimeSpan When)> _queuedEmotes = new();

    private TimeSpan _nextTemperatureUpdate;

    private void InitializeEffects()
    {
        SubscribeLocalEvent<VirusDisfiguredComponent, ComponentStartup>(OnDisfiguredChanged);
        SubscribeLocalEvent<VirusDisfiguredComponent, ComponentShutdown>(OnDisfiguredChanged);
    }

    private void OnDisfiguredChanged<T>(Entity<VirusDisfiguredComponent> ent, ref T args)
    {
        _identity.QueueIdentityUpdate(ent);
    }

    [Dependency] private IdentitySystem _identity = default!;

    private void UpdateEffects()
    {
        var now = _timing.CurTime;

        for (var i = _tempComponents.Count - 1; i >= 0; i--)
        {
            var (host, type, end) = _tempComponents[i];
            if (now < end)
                continue;

            _tempComponents.RemoveAt(i);
            if (!TerminatingOrDeleted(host))
                RemComp(host, type);
        }

        for (var i = _queuedEmotes.Count - 1; i >= 0; i--)
        {
            var (host, emote, when) = _queuedEmotes[i];
            if (now < when)
                continue;

            _queuedEmotes.RemoveAt(i);
            if (!TerminatingOrDeleted(host))
                _chat.TryEmoteWithChat(host, emote, ignoreActionBlocker: true, forceEmote: true);
        }

        if (now < _nextTemperatureUpdate)
            return;

        _nextTemperatureUpdate = now + TimeSpan.FromSeconds(1);

        // fevers and chills pull the body towards a shifted temperature
        var query = EntityQueryEnumerator<VirusTemperatureComponent, TemperatureComponent>();
        while (query.MoveNext(out var uid, out var fever, out var temp))
        {
            var offset = fever.Offsets.Values.Sum();
            if (MathF.Abs(offset) < 0.01f)
                continue;

            var target = NormalTemperature(uid) + offset;
            var change = Math.Clamp(target - temp.CurrentTemperature, -3f, 3f);
            if (MathF.Abs(change) < 0.01f)
                continue;

            _temperature.ChangeHeat(uid, change * _temperature.GetHeatCapacity(uid, temp), true, temp);
        }
    }

    #region Symptom actions

    public override void RunStageAction(VirusSymptomArgs args, VirusStageAction action)
    {
        var host = args.Host;
        if (action.RequireAlive && !_mobState.IsAlive(host))
            return;

        if (action.Messages.Count > 0)
            PopupHost(host, _random.Pick(action.Messages), action.PopupType);

        if (action.OthersMessages.Count > 0)
            PopupOthers(host, _random.Pick(action.OthersMessages), action.PopupType);

        if (action.Emote is { } emote)
        {
            _chat.TryEmoteWithChat(host, emote, ignoreActionBlocker: true, forceEmote: true);
            for (var i = 1; i <= action.RepeatEmote; i++)
            {
                _queuedEmotes.Add((host, emote, _timing.CurTime + TimeSpan.FromSeconds(i)));
            }
        }

        if (action.SpreadRange is { } range)
        {
            if (action.BoostedSpreadRange is { } boosted && args.HasFlag("spreadBoost"))
                range = boosted;
            AirborneSpread(host, args.Virus, range, true, action.SpreadFacing);
        }

        var scale = action.ScaleByPower ? args.Power : 1f;
        if (action.RandomScale is { } random)
            scale *= _random.NextFloat(random.X, random.Y);

        foreach (var effect in action.Effects)
        {
            _effects.TryApplyEffect(host, effect, scale);
        }

        foreach (var (reagent, amount) in action.AddReagents)
        {
            AddReagent(host, reagent, amount * scale);
        }

        foreach (var (reagent, amount) in action.RemoveReagents)
        {
            RemoveReagent(host, reagent, amount * scale);
        }

        if (action.Hunger != 0 || action.Thirst != 0)
            ModifyNutrition(host, action.Hunger * scale, action.Thirst * scale);

        if (action.TempComponents != null)
        {
            var end = _timing.CurTime + TimeSpan.FromSeconds(action.TempDuration);
            foreach (var (_, entry) in action.TempComponents)
            {
                var type = entry.Component.GetType();
                if (HasComp(host, type))
                    continue;

                AddComponentCopy(host, entry.Component);
                _tempComponents.Add((host, type, end));
            }
        }

        if (action.DropTinyItems
            && _hands.TryGetActiveItem(host, out var held)
            && TryComp<ItemComponent>(held, out var item)
            && item.Size == "Tiny")
        {
            _hands.TryDrop(host, held.Value, checkActionBlocker: false);
        }

        if (action.InfectWith is { } other)
        {
            var host2 = host;
            if (TryInfect(host2, other))
            {
                Cure(host2, args.Virus, false);
                return;
            }
        }

        if (action.Cure)
        {
            Cure(host, args.Virus);
            return;
        }

        if (action.ReduceStage)
            SetStage(host, args.Virus, args.Virus.Comp.Stage - 1);

        if (action.ThrowBackwards > 0)
        {
            var xform = Transform(host);
            var backwards = -_transformSystem.GetWorldRotation(xform).ToWorldVec();
            var distance = _random.NextFloat(1f, action.ThrowBackwards);
            var coords = xform.Coordinates.Offset(backwards * distance);
            _throwing.TryThrow(host, coords, 5f, host, 0f, doSpin: false);
        }
    }

    private void AddComponentCopy(EntityUid host, IComponent source)
    {
        var comp = (Component) _factory.GetComponent(source.GetType());
        var temp = (object) comp;
        _serialization.CopyTo(source, ref temp, notNullableOverride: true);
        AddComp(host, (Component) temp!, true);
    }

    public override void SetSymptomComponents(VirusSymptomArgs args, ComponentRegistry components, bool active)
    {
        var host = args.Host;
        foreach (var (name, entry) in components)
        {
            var type = entry.Component.GetType();
            if (active)
            {
                if (HasComp(host, type))
                    continue;

                AddComponentCopy(host, entry.Component);
                args.State.AddedComponents.Add(name);
            }
            else if (args.State.AddedComponents.Remove(name))
            {
                RemComp(host, type);
            }
        }
    }

    public override void PopupHost(EntityUid host, LocId message, PopupType type = PopupType.SmallCaution)
    {
        _popup.PopupEntity(Loc.GetString(message, ("target", Identity.Entity(host, EntityManager))), host, host, type);
    }

    public override void PopupOthers(EntityUid host, LocId message, PopupType type = PopupType.SmallCaution)
    {
        _popup.PopupEntity(Loc.GetString(message, ("target", Identity.Entity(host, EntityManager))),
            host,
            Filter.PvsExcept(host),
            true,
            type);
    }

    #endregion

    #region Damage

    public override bool HealHost(EntityUid host, float brute, float burn, float toxin = 0f, float oxy = 0f)
    {
        if (!TryComp<DamageableComponent>(host, out var damageable))
            return false;

        var spec = new DamageSpecifier();
        var any = false;
        any |= AddGroup(spec, damageable, "Brute", brute);
        any |= AddGroup(spec, damageable, "Burn", burn);
        any |= AddGroup(spec, damageable, "Toxin", toxin);
        any |= AddGroup(spec, damageable, "Airloss", oxy);

        if (!any)
            return false;

        _damageable.TryChangeDamage((host, damageable), spec, true, false);
        return true;
    }

    /// <summary>
    /// Positive amounts heal the group (if damaged), negative amounts damage it.
    /// </summary>
    private bool AddGroup(DamageSpecifier spec, DamageableComponent damageable, string group, float amount)
    {
        if (amount == 0 || !Proto.TryIndex<DamageGroupPrototype>(group, out var groupProto))
            return false;

        if (amount > 0)
        {
            if (damageable.DamagePerGroup.GetValueOrDefault(group) <= 0)
                return false;
        }

        spec += new DamageSpecifier(groupProto, FixedPoint2.New(-amount));
        return true;
    }

    public override float GetDamage(EntityUid host, string group)
    {
        if (!TryComp<DamageableComponent>(host, out var damageable))
            return 0f;

        return damageable.DamagePerGroup.GetValueOrDefault(group).Float();
    }

    public override bool IsCritical(EntityUid host)
    {
        return _mobState.IsCritical(host);
    }

    public override float InjuryFraction(EntityUid host)
    {
        if (!_thresholds.TryGetThresholdForState(host, MobState.Critical, out var crit) || crit <= 0)
            return 0f;

        var damage = GetDamage(host, "Brute") + GetDamage(host, "Burn");
        return damage / crit.Value.Float();
    }

    #endregion

    #region Chemicals

    private bool TryGetBloodstream(EntityUid host, out Entity<Content.Shared.Chemistry.Components.SolutionComponent> solution)
    {
        solution = default;
        if (!TryComp<BloodstreamComponent>(host, out var blood)
            || !_solutions.TryGetSolution(host, blood.BloodSolutionName, out var soln, out _))
            return false;

        solution = soln.Value;
        return true;
    }

    public override bool HasReagent(EntityUid host, ProtoId<ReagentPrototype> reagent, FixedPoint2? min = null)
    {
        if (!TryGetBloodstream(host, out var soln))
            return false;

        var amount = soln.Comp.Solution.GetTotalPrototypeQuantity(reagent);
        return min == null ? amount > 0 : amount >= min.Value;
    }

    public override FixedPoint2 RemoveReagent(EntityUid host, ProtoId<ReagentPrototype> reagent, FixedPoint2 amount)
    {
        if (!TryGetBloodstream(host, out var soln))
            return FixedPoint2.Zero;

        var removed = soln.Comp.Solution.RemoveReagent(reagent, amount, ignoreReagentData: true);
        _solutions.UpdateChemicals(soln, false);
        return removed;
    }

    public override FixedPoint2 PurgeChemicals(EntityUid host, FixedPoint2 amountEach)
    {
        if (!TryGetBloodstream(host, out var soln) || !TryComp<BloodstreamComponent>(host, out var blood))
            return FixedPoint2.Zero;

        var bloodReagents = blood.BloodReferenceSolution.Contents.Select(r => r.Reagent.Prototype).ToHashSet();
        var total = FixedPoint2.Zero;
        foreach (var reagent in soln.Comp.Solution.Contents.ToArray())
        {
            if (bloodReagents.Contains(reagent.Reagent.Prototype))
                continue;

            total += soln.Comp.Solution.RemoveReagent(reagent.Reagent, amountEach);
        }

        if (total > 0)
            _solutions.UpdateChemicals(soln, false);

        return total;
    }

    public override void AddReagent(EntityUid host, ProtoId<ReagentPrototype> reagent, FixedPoint2 amount)
    {
        if (amount <= 0 || !TryGetBloodstream(host, out var soln))
            return;

        _solutions.TryAddReagent(soln, reagent, amount, out _);
    }

    #endregion

    #region Temperature

    private float NormalTemperature(EntityUid host)
    {
        return TryComp<Content.Server.Body.Components.ThermalRegulatorComponent>(host, out var regulator)
            ? regulator.NormalBodyTemperature
            : Atmospherics.NormalBodyTemperature;
    }

    public override void SetTemperatureOffset(EntityUid host, string key, float offset)
    {
        if (MathF.Abs(offset) < 0.01f)
        {
            if (!TryComp<VirusTemperatureComponent>(host, out var existing))
                return;

            existing.Offsets.Remove(key);
            if (existing.Offsets.Count == 0)
                RemComp<VirusTemperatureComponent>(host);
            return;
        }

        EnsureComp<VirusTemperatureComponent>(host).Offsets[key] = offset;
    }

    public override float RegulateTemperature(EntityUid host, float maxChange)
    {
        if (!TryComp<TemperatureComponent>(host, out var temp))
            return 0f;

        var difference = NormalTemperature(host) - temp.CurrentTemperature;
        var change = Math.Clamp(difference, -maxChange, maxChange);
        if (MathF.Abs(change) > 0.01f)
            _temperature.ChangeHeat(host, change * _temperature.GetHeatCapacity(host, temp), true, temp);

        return difference;
    }

    public override (float Cold, float Heat) GetSafeTemperatureOffsets(EntityUid host)
    {
        var normal = NormalTemperature(host);
        if (!TryComp<TemperatureDamageComponent>(host, out var damage))
            return (-50f, 50f);

        return (damage.ColdDamageThreshold - normal, damage.HeatDamageThreshold - normal);
    }

    public override float GetFireStacks(EntityUid host)
    {
        return TryComp<Content.Shared.Atmos.Components.FlammableComponent>(host, out var flammable) ? flammable.FireStacks : 0f;
    }

    public override void AdjustFireStacks(EntityUid host, float stacks, bool ignite)
    {
        _flammable.AdjustFireStacks(host, stacks, ignite: ignite);
    }

    public override void Explode(EntityUid host, float intensity)
    {
        _explosion.QueueExplosion(host, "Default", intensity, 1f, Math.Max(intensity / 4f, 2f), canCreateVacuum: false);
    }

    #endregion

    #region Body

    public override void ModifyNutrition(EntityUid host, float hunger, float thirst)
    {
        if (hunger != 0)
            _hunger.ModifyHunger(host, hunger);

        if (thirst != 0 && TryComp<ThirstComponent>(host, out var thirstComp))
            _thirst.ModifyThirst(host, thirstComp, thirst);
    }

    private bool IsMalnourished(EntityUid host)
    {
        return TryComp<HungerComponent>(host, out var hunger) && hunger.CurrentThreshold <= HungerThreshold.Starving;
    }

    private bool IsBuckled(EntityUid host)
    {
        return TryComp<BuckleComponent>(host, out var buckle) && buckle.Buckled;
    }

    public override void SetMetabolismBoost(EntityUid host, float multiplier)
    {
        var has = TryComp<VirusMetabolismComponent>(host, out var comp);
        if (MathF.Abs(multiplier - 1f) < 0.01f)
        {
            if (!has)
                return;

            RemComp<VirusMetabolismComponent>(host);
        }
        else
        {
            comp ??= AddComp<VirusMetabolismComponent>(host);
            if (has && MathF.Abs(comp.Multiplier - multiplier) < 0.01f)
                return;

            comp.Multiplier = multiplier;
        }

        // the multiplier is applied to update intervals, so a faster metabolism is a smaller number
        var ev = new ApplyMetabolicMultiplierEvent(1f / multiplier);
        RaiseLocalEvent(host, ref ev);
    }

    public override bool IsSleeping(EntityUid host)
    {
        return HasComp<SleepingComponent>(host);
    }

    public override void ForceSleep(EntityUid host, TimeSpan duration)
    {
        _status.TryAddStatusEffectDuration(host, ForcedSleep, duration);
    }

    public override void WakeUp(EntityUid host)
    {
        _status.TryRemoveStatusEffect(host, ForcedSleep);
        if (TryComp<SleepingComponent>(host, out var sleeping))
            _sleeping.TryWaking((host, sleeping), true);
    }

    #endregion

    #region Appearance and identity

    public override void SetVoiceOverride(EntityUid host, string? name)
    {
        if (name == null)
        {
            if (HasComp<VirusVoiceComponent>(host))
            {
                RemComp<VirusVoiceComponent>(host);
                RemComp<VoiceOverrideComponent>(host);
            }

            return;
        }

        if (HasComp<VoiceOverrideComponent>(host) && !HasComp<VirusVoiceComponent>(host))
            return; // someone else's voice changer

        EnsureComp<VirusVoiceComponent>(host);
        var voice = EnsureComp<VoiceOverrideComponent>(host);
        voice.NameOverride = name;
        voice.Enabled = true;
    }

    public override string RandomName(EntityUid host)
    {
        if (TryComp<HumanoidAppearanceComponent>(host, out var humanoid))
            return _naming.GetName(humanoid.Species, humanoid.Gender);

        return _naming.GetName("Human");
    }

    public override void ChangeAppearance(VirusSymptomArgs args, VirusAppearanceChange change)
    {
        var host = args.Host;
        if (!TryComp<HumanoidAppearanceComponent>(host, out var humanoid))
            return;

        switch (change)
        {
            case VirusAppearanceChange.Beard:
            {
                var index = Math.Clamp(args.Stage - 2, 0, Beards.Length - 1);
                if (args.Stage < 2)
                    return;

                var beard = Beards[index];
                if (humanoid.MarkingSet.TryGetCategory(MarkingCategories.FacialHair, out var current)
                    && current.Any(m => m.MarkingId == beard))
                    return;

                humanoid.MarkingSet.RemoveCategory(MarkingCategories.FacialHair);
                _humanoid.AddMarking(host, beard, humanoid.CachedHairColor ?? Color.Black, true, true, humanoid);
                PopupHost(host, "virus-beard-grow", PopupType.Small);
                break;
            }
            case VirusAppearanceChange.Balding:
            {
                if (humanoid.MarkingSet.TryGetCategory(MarkingCategories.Hair, out var hair)
                    && hair.Any(m => m.MarkingId == BaldingHair))
                    return;

                var color = hair?.FirstOrDefault()?.MarkingColors.FirstOrDefault() ?? Color.Black;
                humanoid.MarkingSet.RemoveCategory(MarkingCategories.Hair);
                _humanoid.AddMarking(host, BaldingHair, color, true, true, humanoid);
                PopupHost(host, "virus-hair-balding", PopupType.SmallCaution);
                break;
            }
            case VirusAppearanceChange.Bald:
            {
                if (!humanoid.MarkingSet.TryGetCategory(MarkingCategories.Hair, out var hair) || hair.Count == 0)
                    return;

                humanoid.MarkingSet.RemoveCategory(MarkingCategories.Hair);
                Dirty(host, humanoid);
                PopupHost(host, "virus-hair-bald", PopupType.MediumCaution);
                break;
            }
            case VirusAppearanceChange.RandomSkinColor:
            {
                var color = new Color(_random.NextFloat(), _random.NextFloat(), _random.NextFloat());
                _humanoid.SetSkinColor(host, color, true, false, humanoid);
                PopupHost(host, "virus-skin-change", PopupType.SmallCaution);
                break;
            }
            case VirusAppearanceChange.Youth:
            {
                if (args.Stage < 5)
                    return;

                var target = 20;
                if (humanoid.Age <= target)
                    return;

                humanoid.Age = Math.Max(target, humanoid.Age - 1);
                Dirty(host, humanoid);
                break;
            }
        }
    }

    #endregion

    #region Environment

    public override bool InDarkness(EntityUid host)
    {
        if (TryComp<LightDetectionComponent>(host, out var light))
            return !light.OnLight;

        return false;
    }

    public override float StarlightExposure(EntityUid host, float nearSpacePenalty)
    {
        var xform = Transform(host);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return 1f; // floating in space

        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        if (_turf.IsSpace(_map.GetTileRef(gridUid, grid, tile)))
            return 1f;

        // next to space, like by a window
        for (var x = -2; x <= 2; x++)
        {
            for (var y = -2; y <= 2; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                var other = _map.GetTileRef(gridUid, grid, tile + new Vector2i(x, y));
                if (_turf.IsSpace(other))
                    return nearSpacePenalty;
            }
        }

        return 0f;
    }

    public override float PlasmaExposure(EntityUid host)
    {
        if (HasReagent(host, PlasmaReagent))
        {
            RemoveReagent(host, PlasmaReagent, FixedPoint2.New(0.5f));
            return 1f;
        }

        var mixture = _atmosphere.GetContainingMixture((host, Transform(host)), false, true);
        if (mixture != null && mixture.GetMoles(Gas.Plasma) > 1f)
            return 1f;

        return 0f;
    }

    public override bool IsIrradiated(EntityUid host)
    {
        return TryComp<RadiationReceiverComponent>(host, out var receiver) && receiver.CurrentRadiation > 0f;
    }

    #endregion
}

/// <summary>
/// Shifts the body temperature the host tends towards, for fevers and chills.
/// </summary>
[RegisterComponent]
public sealed partial class VirusTemperatureComponent : Component
{
    [ViewVariables]
    public Dictionary<string, float> Offsets = new();
}

/// <summary>
/// Metabolism boost from Metabolic Boost.
/// </summary>
[RegisterComponent]
public sealed partial class VirusMetabolismComponent : Component
{
    [ViewVariables]
    public float Multiplier = 1f;
}

/// <summary>
/// Marks a voice override as coming from Voice Change, so curing it removes only that.
/// </summary>
[RegisterComponent]
public sealed partial class VirusVoiceComponent : Component;
