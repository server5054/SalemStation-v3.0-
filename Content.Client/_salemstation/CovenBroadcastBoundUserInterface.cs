using System.Numerics;
using Content.Shared.CovenEmpowerment;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client.CovenEmpowerment;

public sealed class CovenBroadcastBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    protected override void Open()
    {
        base.Open();
        var window = this.CreateWindow<CovenBroadcastWindow>();
        window.OnSend += (sender, message) => SendMessage(new CovenBroadcastMessage(sender, message));
    }
}

public sealed class CovenBroadcastWindow : DefaultWindow
{
    public event Action<string, string>? OnSend;

    public CovenBroadcastWindow()
    {
        Title = Loc.GetString("coven-broadcast-title");
        MinSize = new Vector2(500, 300);
        var sender = new LineEdit { PlaceHolder = Loc.GetString("coven-broadcast-sender-placeholder") };
        var message = new TextEdit { VerticalExpand = true };
        var send = new Button { Text = Loc.GetString("coven-broadcast-send") };
        send.OnPressed += _ => OnSend?.Invoke(sender.Text, Rope.Collapse(message.TextRope));
        ContentsContainer.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children =
            {
                new Label { Text = Loc.GetString("coven-broadcast-sender") },
                sender,
                new Label { Text = Loc.GetString("coven-broadcast-message") },
                message,
                send,
            }
        });
    }
}
