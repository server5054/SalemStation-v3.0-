using System.Linq;
using Content.Server.Clothing.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CovenIllusion;
using Content.Shared.CovenMember;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CovenIllusion;

public sealed class CovenIllusionSystem : EntitySystem
{
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly ChameleonClothingSystem _chameleon = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CovenIllusionistComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<CovenIllusionistComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<CovenApplyGlamourEvent>(OnApply);
        SubscribeLocalEvent<CovenConfigureGlamourEvent>(OnConfigure);
        SubscribeLocalEvent<ActionComponent, CovenGlamourSaveMessage>(OnSave);
    }

    private void OnInit(EntityUid uid, CovenIllusionistComponent comp, ref ComponentInit args)
    {
        _actions.AddAction(uid, ref comp.ApplyAction, "ActionCovenGlamour");
        _actions.AddAction(uid, ref comp.ConfigureAction, "ActionCovenConfigureGlamour");
        Dirty(uid, comp);
    }

    private void OnShutdown(EntityUid uid, CovenIllusionistComponent comp, ref ComponentShutdown args)
    {
        _actions.RemoveAction(uid, comp.ApplyAction);
        _actions.RemoveAction(uid, comp.ConfigureAction);
    }

    private void OnConfigure(CovenConfigureGlamourEvent args)
    {
        if (args.Handled || !TryComp<CovenIllusionistComponent>(args.Performer, out var comp))
            return;

        _ui.SetUiState(args.Action.Owner, CovenGlamourUiKey.Key, new CovenGlamourUiState(comp.Name, new(comp.Clothing)));
        _ui.TryOpenUi(args.Action.Owner, CovenGlamourUiKey.Key, args.Performer);
        args.Handled = true;
    }

    private void OnSave(Entity<ActionComponent> ent, ref CovenGlamourSaveMessage args)
    {
        if (!TryComp<CovenIllusionistComponent>(args.Actor, out var illusionist) ||
            illusionist.ConfigureAction != ent.Owner)
            return;

        if (args.Name == null || args.Clothing == null || args.Name.Length > 40 ||
            args.Clothing.Count > CovenGlamourSlots.Slots.Count)
        {
            _popup.PopupEntity(Loc.GetString("coven-glamour-invalid"), args.Actor, args.Actor);
            return;
        }

        var name = args.Name.Trim();
        if (name.Any(char.IsControl))
        {
            _popup.PopupEntity(Loc.GetString("coven-glamour-invalid"), args.Actor, args.Actor);
            return;
        }

        foreach (var (slot, id) in args.Clothing)
        {
            if (string.IsNullOrEmpty(slot) || string.IsNullOrEmpty(id.Id) || id.Id.Length > 128 ||
                !CovenGlamourSlots.Slots.TryGetValue(slot, out var flags) ||
                !_prototypes.TryIndex(id, out EntityPrototype? proto) ||
                !_chameleon.IsValidTarget(proto, flags))
            {
                _popup.PopupEntity(Loc.GetString("coven-glamour-invalid"), args.Actor, args.Actor);
                return;
            }
        }

        illusionist.Name = name;
        illusionist.Clothing = new(args.Clothing);
        _ui.SetUiState(ent.Owner, CovenGlamourUiKey.Key, new CovenGlamourUiState(name, new(illusionist.Clothing)));
    }

    private void OnApply(CovenApplyGlamourEvent args)
    {
        if (args.Handled || !TryComp<CovenIllusionistComponent>(args.Performer, out var illusionist))
            return;

        if (args.Target == args.Performer || HasComp<CovenMemberComponent>(args.Target) ||
            !HasComp<ActorComponent>(args.Target) || !HasComp<InventoryComponent>(args.Target))
        {
            _popup.PopupEntity(Loc.GetString("coven-glamour-invalid-target"), args.Performer, args.Performer);
            return;
        }

        if (TryComp<CovenGlamourComponent>(args.Target, out var existing))
        {
            if (existing.Caster != args.Performer)
            {
                _popup.PopupEntity(Loc.GetString("coven-glamour-other-caster"), args.Performer, args.Performer);
                return;
            }

            RemComp<CovenGlamourComponent>(args.Target);
            args.Handled = true;
            return;
        }

        if (illusionist.Name.Length == 0 && illusionist.Clothing.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("coven-glamour-empty"), args.Performer, args.Performer);
            return;
        }

        var glamour = EnsureComp<CovenGlamourComponent>(args.Target);
        glamour.Name = illusionist.Name;
        glamour.Clothing = new(illusionist.Clothing);
        glamour.Caster = args.Performer;
        Dirty(args.Target, glamour);
        args.Handled = true;
    }
}
