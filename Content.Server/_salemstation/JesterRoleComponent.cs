using Content.Shared.Roles.Components;

namespace Content.Server._salemstation;

[RegisterComponent]
public sealed partial class JesterRoleComponent : BaseMindRoleComponent
{
    public bool ExecutedByTribunal;
    public bool GhostKillUsed;
    public EntityUid? GhostKillAction;
}
