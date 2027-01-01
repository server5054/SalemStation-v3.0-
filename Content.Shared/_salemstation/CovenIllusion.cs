using Content.Shared.Actions;
using Content.Shared.Inventory;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CovenIllusion;

[RegisterComponent, NetworkedComponent]
public sealed partial class CovenIllusionistComponent : Component
{
    [DataField] public EntityUid? ApplyAction;
    [DataField] public EntityUid? ConfigureAction;
    [DataField] public string Name = string.Empty;
    [DataField] public Dictionary<string, EntProtoId> Clothing = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class CovenGlamourComponent : Component
{
    [DataField, AutoNetworkedField] public string Name = string.Empty;
    [DataField, AutoNetworkedField] public Dictionary<string, EntProtoId> Clothing = new();
    [DataField] public EntityUid Caster;
}

public sealed partial class CovenApplyGlamourEvent : EntityTargetActionEvent;
public sealed partial class CovenConfigureGlamourEvent : InstantActionEvent;

public static class CovenGlamourSlots
{
    public static readonly Dictionary<string, SlotFlags> Slots = new()
    {
        ["head"] = SlotFlags.HEAD,
        ["eyes"] = SlotFlags.EYES,
        ["ears"] = SlotFlags.EARS,
        ["mask"] = SlotFlags.MASK,
        ["outerClothing"] = SlotFlags.OUTERCLOTHING,
        ["jumpsuit"] = SlotFlags.INNERCLOTHING,
        ["neck"] = SlotFlags.NECK,
        ["back"] = SlotFlags.BACK,
        ["belt"] = SlotFlags.BELT,
        ["gloves"] = SlotFlags.GLOVES,
        ["shoes"] = SlotFlags.FEET,
    };
}

[Serializable, NetSerializable]
public enum CovenGlamourUiKey : byte { Key }

[Serializable, NetSerializable]
public sealed class CovenGlamourUiState(string name, Dictionary<string, EntProtoId> clothing) : BoundUserInterfaceState
{
    public readonly string Name = name;
    public readonly Dictionary<string, EntProtoId> Clothing = clothing;
}

[Serializable, NetSerializable]
public sealed class CovenGlamourSaveMessage(string name, Dictionary<string, EntProtoId> clothing) : BoundUserInterfaceMessage
{
    public readonly string Name = name;
    public readonly Dictionary<string, EntProtoId> Clothing = clothing;
}
