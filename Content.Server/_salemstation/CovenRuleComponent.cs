using System.Collections.Generic;

namespace Content.Server.CovenRule;

[RegisterComponent]
public sealed partial class CovenRuleComponent : Component
{
    [DataField]
    public List<EntityUid> ActiveAntags = new();

    public bool WeWon = false;

    [DataField]
    public bool EnableVictory = true;

    public TimeSpan? EmpowermentAt;
    public EntityUid? Empowered;
}
