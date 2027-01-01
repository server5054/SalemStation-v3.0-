using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Shared.Actions;

namespace Content.Shared.CovenHexAbilityEvents;
public sealed partial class CovenHexPlayerActionEvent : EntityTargetActionEvent
{
    public CovenHexPlayerActionEvent()
    {

    }
}

// Needs to inherit from InstantActionEvent because it fires immediately on click
public sealed partial class CovenTriggerHexActionEvent : InstantActionEvent
{
    public CovenTriggerHexActionEvent()
    {

    }
}

// Lives in Shared (not Server) because the client deserializes it from the
// ActionAntagMindSwap prototype via !type: — server-only types break client prototype loading.
public sealed partial class AntagMindSwapActionEvent : EntityTargetActionEvent
{
}
