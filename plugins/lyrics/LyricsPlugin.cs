// Quillion plugin: Lyrics. The words of your Spotify song on top of your game, line by line with the music,
// and the music quality of Spotify (SpotifyQuality.cs).
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionLyrics
{
    public partial class LyricsPlugin : KitPlugin
    {
        static Pulse.PulseApp A { get { return Q.App; } }
        public override void Start()
        {
            LoadPage("lyrics"); WireLyrics();
            if (!Q.Hotkey('L', LyricsHotkey)) Log("Hotkey Ctrl+Shift+L is already used by another app.", "warn");
        }
        public override void Show(string id, StackPanel body)
        {
            var old = page.Parent as Panel; if (old != null) old.Children.Remove(page);
            body.Children.Add(page); LyricsUi(); body.Children.Add(new System.Windows.Controls.Border { Height = 8 }); QualityCard(body);
        }
        public override void MusicTick() { LyricsTick(); }
        public override void Closing() { LyricsHide(); }
        public override void Test(System.Action<string, bool> ok) { ok("lyrics: its page is there", E<Slider>("LyricsSize") != null && E<Button>("Lyrics_own") != null); QualityTest(ok); }
    }
}
