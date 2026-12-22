// Quillion V2: when does the first run flow show? Only for a brand-new profile.
namespace Pulse
{
    public partial class PulseApp
    {
        /// True only when settings.ini did not exist at the start and the setup was not finished.
        /// Everyone who already had a settings file got setupDone=1 when it was loaded (see Settings.Load).
        bool FirstRunNeeded()
        {
            if (Settings.Get("setupDone") == "1") return false;
            if (Settings.Existed && Settings.Get("setupDone") != "0") return false;
            Settings.Set("setupDone", "0"); // stops in the middle? then the flow comes back next time
            return true;
        }

        /// The flow is finished (or skipped): never show it again.
        void FirstRunDone()
        {
            Settings.Set("setupDone", "1");
        }
    }
}
