using System.Linq;
using System.Numerics;
using Content.Client.Clothing.Systems;
using Content.Shared.CovenIllusion;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client.CovenIllusion;

public sealed class CovenGlamourBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CovenGlamourWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<CovenGlamourWindow>();
        _window.OnSave += (name, clothing) => SendMessage(new CovenGlamourSaveMessage(name, clothing));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is CovenGlamourUiState glamour)
            _window?.UpdateState(glamour);
    }
}

public sealed class CovenGlamourWindow : DefaultWindow
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IEntityManager _entities = default!;
    private readonly LineEdit _name;
    private readonly Dictionary<string, OptionButton> _options = new();
    public event Action<string, Dictionary<string, EntProtoId>>? OnSave;

    public CovenGlamourWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("coven-glamour-ui-title");
        MinSize = new Vector2(500, 550);
        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        ContentsContainer.AddChild(column);
        column.AddChild(new Label { Text = Loc.GetString("coven-glamour-ui-name") });
        column.AddChild(_name = new LineEdit { PlaceHolder = Loc.GetString("coven-glamour-ui-name-placeholder") });
        var choicesColumn = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        column.AddChild(new ScrollContainer { VerticalExpand = true, Children = { choicesColumn } });
        var chameleon = _entities.System<ChameleonClothingSystem>();
        foreach (var (slot, flags) in CovenGlamourSlots.Slots)
        {
            choicesColumn.AddChild(new Label { Text = Loc.GetString($"coven-glamour-slot-{slot}") });
            var option = new OptionButton { HorizontalExpand = true };
            option.AddItem(Loc.GetString("coven-glamour-ui-unchanged"), 0);
            var choices = chameleon.GetValidTargets(flags)
                .Select(id => (Id: id, Proto: _prototypes.Index(id)))
                .OrderBy(x => x.Proto.Name)
                .ThenBy(x => x.Id.Id);
            var index = 1;
            foreach (var choice in choices)
            {
                option.AddItem(choice.Proto.Name, index);
                option.SetItemMetadata(index, choice.Id.Id);
                index++;
            }
            option.OnItemSelected += args => option.SelectId(args.Id);
            option.SelectId(0);
            _options[slot] = option;
            choicesColumn.AddChild(option);
        }

        var save = new Button { Text = Loc.GetString("coven-glamour-ui-save") };
        save.OnPressed += _ =>
        {
            var clothing = new Dictionary<string, EntProtoId>();
            foreach (var (slot, option) in _options)
            {
                if (option.SelectedMetadata is string id)
                    clothing[slot] = id;
            }
            OnSave?.Invoke(_name.Text, clothing);
        };
        column.AddChild(save);
    }

    public void UpdateState(CovenGlamourUiState state)
    {
        _name.Text = state.Name;
        foreach (var (slot, option) in _options)
        {
            option.SelectId(0);
            if (!state.Clothing.TryGetValue(slot, out var selected))
                continue;
            for (var i = 1; i < option.ItemCount; i++)
            {
                if (option.GetItemMetadata(i) is string id && id == selected.Id)
                {
                    option.SelectId(i);
                    break;
                }
            }
        }
    }
}
