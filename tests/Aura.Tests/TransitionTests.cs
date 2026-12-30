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

        window.ShowToast("One");
        window.HideToast();
        check(window._toast == null, "without motion a notice closes at once");
        window.StartCrossfade();
        window.ShiftRows(1, 3);
        check(
            window._oldFrame == IntPtr.Zero && window.GetRowShift(1) == 0,
            "without motion pages and rows change at once"
        );

        window._motion.IsEnabled = true;
        window.ShowToast("Two");
        window._toastShownAt = NowMs - 1000;
        // The first drawing takes longer, and the notice only needs a moment to leave.
        Save();
        window.HideToast();
        window._toastLeftAt = NowMs - 60;
        long leftAt = window._toastLeftAt;
        window.HideToast();
        Save("motion-toast-leaving");
        check(
            window._toast != null && window._toastLeftAt == leftAt,
            "a notice slides out and a second call does not restart it"
        );
        window._toastLeftAt = NowMs - 1000;
        Save();
        check(window._toast == null, "the notice is gone when it has left");
        window.HideToast();
        window.ShowToast("Three");
        check(window._toastLeftAt == 0, "a new notice replaces the one that leaves");
        window._toast = null;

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

        window._page = Page.Playlist;
        window._currentItem = new MediaItem("mine", "Mia", OwnerId: "me");
        window._ownUserId = "me";
        window._tracks.AddRange(window._demoSongs.Take(9));
        window._trackOffset = window._trackTotal = window._tracks.Count;
        window._draggedListRow = 2;
        window._widgets.Pointer = new(500, 560);
        window._poppedHeartId = window._tracks[0].Id;
        window._heartPoppedAt = NowMs - 150;
        Save("motion-drag-row");
        window._draggedListRow = -1;
        window._widgets.Pointer = new(-1, -1);

        window._isPlaying = true;
        window._upcoming.Clear();
        window._upcoming.AddRange(window._demoSongs.Take(5));
        window.ToggleOverlay(Overlay.Queue);
        window._overlayOpenedAt = 0;
        window._widgets.Pointer = new(900, 420);
        window._draggedQueueRow = 1;
        window._currentTrack = window._demoSongs[5];
        Save();
        window._playerCoverAt = NowMs - 70;
        window._poppedHeartId = window._demoSongs[3].Id;
        window._currentTrack = window._currentTrack with { Id = window._poppedHeartId };
        window._heartPoppedAt = NowMs - 120;
        Save("motion-queue-heart-cover");
        window._draggedQueueRow = -1;
        window._widgets.Pointer = new(-1, -1);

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
        window._motion.IsEnabled = false;
        window.DisposeGraphics();
    }
}
