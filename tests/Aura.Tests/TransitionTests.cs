namespace Aura;

internal sealed partial class MainWindow
{
    private static void TestTransitions(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true, testApi: new SpotifyClient(new SlowServer()));
        window.FillWithDemoMusic();
        void Save(string name = null)
        {
            window.ClientSize = new(1170, 758);
            using var image = new Bitmap(1170, 758);
            using (var graphics = Graphics.FromImage(image))
                window.DrawWindow(graphics);
            if (name != null)
                image.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
        }

        using (var plain = new Bitmap(80, 80))
        {
            using (var graphics = Graphics.FromImage(plain))
                graphics.Clear(Color.Red);
            using var rounded = CreateRoundedPicture(plain, 40, 40, GetCoverRadius(40));
            check(
                rounded.GetPixel(0, 0).A == 0
                    && rounded.GetPixel(39, 39).A == 0
                    && rounded.GetPixel(20, 20).ToArgb() == Color.Red.ToArgb(),
                "covers lose their corners and keep their colours"
            );
        }

        window.Notices.Show("One");
        window.Notices.Hide();
        check(window.Notices.Current == null, "without motion a notice closes at once");
        window.StartCrossfade();
        window.ShiftRows(1, 3);
        check(
            window._oldFrame == IntPtr.Zero && window.GetRowShift(1) == 0,
            "without motion pages and rows change at once"
        );

        window.Motion.IsEnabled = true;
        window.Notices.Show("Two");
        window.Notices.ShownAt = NowMs - 1000;
        // The first drawing takes longer, and the notice only needs a moment to leave.
        Save();
        window.Notices.Hide();
        window.Notices.LeftAt = NowMs - 60;
        long leftAt = window.Notices.LeftAt;
        window.Notices.Hide();
        Save("motion-toast-leaving");
        check(
            window.Notices.Current != null && window.Notices.LeftAt == leftAt,
            "a notice slides out and a second call does not restart it"
        );
        window.Notices.LeftAt = NowMs - 1000;
        Save();
        check(window.Notices.Current == null, "the notice is gone when it has left");
        window.Notices.Hide();
        window.Notices.Show("Three");
        check(window.Notices.LeftAt == 0, "a new notice replaces the one that leaves");
        window.Notices.Current = null;

        window.ShiftRows(1, 3);
        window._shiftedAt = NowMs - 10;
        bool goesDown =
            window.GetRowShift(0) == 0
            && window.GetRowShift(1) > 0
            && window.GetRowShift(2) > 0
            && window.GetRowShift(3) == 0;
        window.ShiftRows(3, 1);
        window._shiftedAt = NowMs - 10;
        bool goesUp =
            window.GetRowShift(1) == 0
            && window.GetRowShift(2) < 0
            && window.GetRowShift(3) < 0
            && window.GetRowShift(4) == 0;
        window._shiftedAt = NowMs - 1000;
        check(
            goesDown && goesUp && window.GetRowShift(2) == 0,
            "only the rows that make room slide, and they end in their place"
        );

        window.Page = Page.Playlist;
        window.CurrentItem = new MediaItem("mine", "Mia", OwnerId: "me");
        window.PlaylistEditor.OwnUserId = "me";
        window.Tracks.AddRange(window._demoSongs.Take(9));
        window.TrackOffset = window.TrackListScreen.TrackTotal = window.Tracks.Count;
        window.TrackListScreen.DraggedListRow = 2;
        window.Widgets.Pointer = new(500, 560);
        window._poppedHeartId = window.Tracks[0].Id;
        window._heartPoppedAt = NowMs - 150;
        Save("motion-drag-row");
        window.TrackListScreen.DraggedListRow = -1;
        window.Widgets.Pointer = new(-1, -1);

        window.Player.IsPlaying = true;
        window.Player.Upcoming.Clear();
        window.Player.Upcoming.AddRange(window._demoSongs.Take(5));
        window.ToggleOverlay(Overlay.Queue);
        window._overlayOpenedAt = 0;
        window.Widgets.Pointer = new(900, 420);
        window.QueuePanel.DraggedRow = 1;
        window.Player.CurrentTrack = window._demoSongs[5];
        Save();
        window.PlayerBar.PlayerCoverAt = NowMs - 70;
        window._poppedHeartId = window._demoSongs[3].Id;
        window.Player.CurrentTrack = window.Player.CurrentTrack with { Id = window._poppedHeartId };
        window._heartPoppedAt = NowMs - 120;
        Save("motion-queue-heart-cover");
        window.QueuePanel.DraggedRow = -1;
        window.Widgets.Pointer = new(-1, -1);

        // The previous page needs a real window to be copied.
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new(-4000, -4000);
        window.ShowInTaskbar = false;
        window.Show();
        window.Refresh();
        window.StartCrossfade();
        bool isTaken = window._oldFrame != IntPtr.Zero;
        IntPtr first = window._oldFrame;
        window.StartCrossfade();
        bool isShared = window._oldFrame == first;
        window._crossfadeAt = NowMs - 1000;
        Save();
        check(
            isTaken && isShared && window._oldFrame == IntPtr.Zero,
            "one picture serves the whole click and is freed when it has faded"
        );
        window.Hide();
        window.Motion.IsEnabled = false;
        window.DisposeGraphics();
    }
}
