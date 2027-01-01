// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Werewolf;
using Content.Goobstation.Shared.Werewolf.Components;
using Content.Goobstation.Shared.Werewolf.Systems;
using Robust.Client.GameObjects;

namespace Content.Goobstation.Client.Werewolf;

public sealed partial class WerewolfSystem : SharedWerewolfSystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WerewolfFormComponent, ComponentStartup>(OnFormStartup);
        SubscribeLocalEvent<WerewolfFormComponent, AfterAutoHandleStateEvent>(OnFormState);
    }

    private void OnFormStartup(Entity<WerewolfFormComponent> ent, ref ComponentStartup args)
    {
        UpdateColors(ent);
    }

    private void OnFormState(Entity<WerewolfFormComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateColors(ent);
    }

    private void UpdateColors(Entity<WerewolfFormComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        SetColor((ent, sprite), WerewolfVisualLayers.Fur, ent.Comp.FurColor);
        SetColor((ent, sprite), WerewolfVisualLayers.Eyes, ent.Comp.EyeColor);
    }

    private void SetColor(Entity<SpriteComponent?> ent, WerewolfVisualLayers key, Color color)
    {
        if (_sprite.LayerMapTryGet(ent, key, out var layer, false))
            _sprite.LayerSetColor(ent, layer, color);
    }
}
