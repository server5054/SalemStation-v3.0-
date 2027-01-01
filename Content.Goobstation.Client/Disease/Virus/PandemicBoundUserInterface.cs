// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Disease.Virus;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Goobstation.Client.Disease.Virus;

[UsedImplicitly]
public sealed class PandemicBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private PandemicWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<PandemicWindow>();
        _window.OnCulture += index => SendMessage(new PandemicCreateCultureMessage(index));
        _window.OnVaccine += id => SendMessage(new PandemicCreateVaccineMessage(id));
        _window.OnRename += (index, name) => SendMessage(new PandemicRenameMessage(index, name));
        _window.OnEject += () => SendMessage(new PandemicEjectMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is PandemicBoundUserInterfaceState cast)
            _window?.UpdateState(cast);
    }
}
