using UnityEngine;
using Verse;

namespace RimBridge
{
    /// <summary>Persisted only if the player opens Mod Settings and changes something.</summary>
    public class BridgeSettings : ModSettings
    {
        /// <summary>false (default) = fair mode ON: bridge reports only what colonists can currently see.</summary>
        public bool revealAll;

        /// <summary>Opt-in: keep the game loop running while the window is unfocused so the bridge stays live.
        /// Session-only; never written to the player's game preferences.</summary>
        public bool keepRunningInBackground;

        /// <summary>Mirror the snapshot into markdown files in a private temp folder so local agents can just read files.</summary>
        public bool exportFiles = true;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref revealAll, "revealAll", false);
            Scribe_Values.Look(ref keepRunningInBackground, "keepRunningInBackground", false);
            Scribe_Values.Look(ref exportFiles, "exportFiles", true);
            base.ExposeData();
        }
    }
}
