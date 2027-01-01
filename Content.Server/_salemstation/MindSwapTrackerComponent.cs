namespace Content.Server.MindSwapTracker
{

    [RegisterComponent]
    public sealed partial class MindSwapTrackerComponent : Component
    {

        // The entity this body swapped with
        [DataField] public EntityUid Partner;

        // Time left in seconds before the swap reverses
        [DataField] public float TimeRemaining;

        // Keeps track of whether this side of the component should handle the reversal 
        // (prevents double-reversing when updating both components)
        [DataField] public bool IsMaster = false;

        [DataField] public EntityUid OriginalMind;
        [DataField] public EntityUid? PartnerMind;
    }
}
