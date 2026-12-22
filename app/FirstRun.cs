// When does the "build your app" flow show? For a brand-new person, and once for everyone after the update to 4.1.
namespace Pulse
{
    public partial class PulseApp
    {
        /// True for a new person who did not finish it yet, and one time for everyone who already used Quillion: what they chose is filled in already.
        /// Everyone who already had a settings file got setupDone=1 when it was loaded (see Settings.Load).
        bool FirstRunNeeded()
        {
            if (Settings.Get("setupDone") == "1") return Settings.Get("customized") != "1";
            if (Settings.Existed && Settings.Get("setupDone") != "0") return Settings.Get("customized") != "1";
            Settings.Set("setupDone", "0"); // stops in the middle? then the flow comes back next time
            return true;
        }

        /// The flow is finished (or skipped): never show it again.
        void FirstRunDone()
        {
            Settings.Set("setupDone", "1");
            Settings.Set("customized", "1");
        }
    }
}
