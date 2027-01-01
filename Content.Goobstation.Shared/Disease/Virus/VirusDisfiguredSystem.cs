// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.IdentityManagement.Components;

namespace Content.Goobstation.Shared.Disease.Virus;

/// <summary>
/// A disfigured face can't be recognised, as if it were covered.
/// </summary>
public sealed class VirusDisfiguredSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VirusDisfiguredComponent, SeeIdentityAttemptEvent>(OnSeeIdentity);
    }

    private void OnSeeIdentity(Entity<VirusDisfiguredComponent> ent, ref SeeIdentityAttemptEvent args)
    {
        args.Cancel();
    }
}
