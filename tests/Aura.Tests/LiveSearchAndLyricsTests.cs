namespace Aura;

internal sealed partial class MainWindow
{
    private sealed class FakeLiveSearchServer : HttpMessageHandler
    {
        public readonly List<string> Queries = [];
        public TaskCompletionSource<HttpResponseMessage> Delayed = new();
        public CancellationToken OldToken;

        public static HttpResponseMessage Results(string value)
        {
            var items = new[] { new { name = value, uri = "spotify:track:live" } };
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { tracks = new { items = items } })
                ),
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string q = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query)["q"];
            Queries.Add(q);
            if (q == "l")
            {
                OldToken = cancellationToken;
                return Delayed.Task;
            }
            return Task.FromResult(Results(q));
        }
    }

    private void TestLiveSearchAndLyrics(Action<bool, string> check, string dir)
    {
        FakeLiveSearchServer fake = new FakeLiveSearchServer();
        using MainWindow window = new MainWindow(true, false, new SpotifyClient(fake));
        window.ClientSize = new(1170, 758);
        void Pump(int positionMs, Func<bool> done)
        {
            long deadline = NowMs + positionMs;
            while (NowMs < deadline && !done())
            {
                Application.DoEvents();
                Thread.Sleep(4);
            }
        }
        window.Navigate(Page.Search);
        window.InputBox.Text = "l";
        Pump(2200, () => fake.Queries.Count > 0);
        check(
            fake.Queries.SequenceEqual(new[] { "l" }) && window.IsLoadingTracks,
            "automatic search from the first letter"
        );
        window.InputBox.Text = "lu";
        window.InputBox.Text = "lun";
        window.InputBox.Text = "moon";
        Pump(2200, () => window.Tracks.Count > 0);
        check(
            fake.Queries.SequenceEqual(new[] { "l", "moon" })
                && window.Tracks.Single().Title == "moon"
                && fake.OldToken.IsCancellationRequested,
            "group fast typing and cancel the earlier request"
        );
        fake.Delayed.SetResult(FakeLiveSearchServer.Results("old"));
        Pump(120, () => false);
        check(
            window.Tracks.Single().Title == "moon" && window.Notices.Text == "",
            "an old reply does not overwrite the new result"
        );
        window.InputBox.Text = "mún";
        Pump(2000, () => window.Tracks.Count > 0);
        check(
            window.Tracks.Single().Title == "mún",
            "update when deleting, pasting or typing accents"
        );
        window.InputBox.Text = "other";
        window.SearchScreen.SubmitAsync().GetAwaiter().GetResult();
        int count = fake.Queries.Count;
        Pump(260, () => false);
        check(
            fake.Queries.Count == count && window.Tracks.Single().Title == "other",
            "Enter prevents a second automatic query"
        );
        window.InputBox.Text = "b";
        window.InputBox.Clear();
        Pump(260, () => false);
        check(
            fake.Queries.Count == count && window.Tracks.Count == 0 && !window.IsLoadingTracks,
            "clearing the box sends no empty query"
        );
        window.InputBox.Text = "abandoned";
        window.Navigate(Page.Home);
        Pump(260, () => false);
        check(
            fake.Queries.Count == count && !window.SearchScreen.Timer.Enabled,
            "leaving Search stops the pending query"
        );
        window.Player.CurrentTrack = new(
            "spotify:track:largo",
            "On the long way back along the coast · Extended test edition",
            "April Moon",
            189000
        );
        window.Motion.IsEnabled = true;
        window.Player.PositionMs = 73000;
        window.Player.PositionUpdatedAt = NowMs;
        using var bmp = new Bitmap(1170, 758);
        using var canvas = Graphics.FromImage(bmp);
        window.DrawWindow(canvas);
        TitleMarquee player = window._titleMarquees[(int)MarqueeSlot.Player];
        check(player.IsScrolling, "long titles scroll in the player");
        float len = player.TextWidth;
        float width = player.Bounds.Width;
        check(
            GetMarqueeOffset(0, len, width, 15).shift == 0
                && GetMarqueeOffset(2900, len, width, 15).shift
                    > GetMarqueeOffset(1700, len, width, 15).shift,
            "initial pause followed by movement to the left"
        );
        check(GetMarqueeOffset(10000, 70, 120, 15).shift == 0, "a short name stays still");
        window.TrackChangedAt = NowMs - 5000;
        foreach (TitleMarquee marquee in window._titleMarquees)
            marquee.StartedAt = NowMs - 3700;
        window.DrawWindow(canvas);
        bmp.Save(Path.Combine(dir, "long-title.png"), System.Drawing.Imaging.ImageFormat.Png);
        window.Motion.IsEnabled = false;
        window.DrawWindow(canvas);
        check(
            !player.IsScrolling && !window._titleTimer.Enabled,
            "respect the Windows reduced motion setting"
        );
        window.Navigate(Page.NowPlaying);
        window.NowPlayingScreen.SongLyrics.Current = Lyrics.Parse(
            string.Join(
                "\n",
                Enumerable
                    .Range(0, 60)
                    .Select(i => $"[{i / 12:00}:{i % 12 * 5:00}.00] Test text {i + 1}")
            )
        );
        window.DrawWindow(canvas);
        check(
            window.NowPlayingScreen.FollowLyrics
                && window.NowPlayingScreen.LastLyricLine == 14
                && window.ScrollTarget > 0,
            "follow the current line when lyrics open"
        );
        TestLyricsStart(check, dir);
        LyricsReaderTests.RunAsync(check).GetAwaiter().GetResult();
        Task.Run(() => LyricsFinderTests.RunAsync(check)).GetAwaiter().GetResult();
        ItemListTests.RunAsync(check).GetAwaiter().GetResult();
        PlayerTests.RunAsync(check).GetAwaiter().GetResult();
        TestMiniLyrics(check, dir);
        TestPalette(check, dir);
        TestSearchBoxAndKeys(check, dir);
        TestFullScreen(check, dir);
        window.ScrollRows(-2);
        check(
            !window.NowPlayingScreen.FollowLyrics && window.NowPlayingScreen.LyricsTimer.Enabled,
            "temporary manual scroll"
        );
        window.NowPlayingScreen.ResumeFollowAt = NowMs - 1;
        window.DrawWindow(canvas);
        check(
            window.NowPlayingScreen.FollowLyrics && window.NowPlayingScreen.LastLyricLine == 14,
            "return to the current line without any button"
        );
        window.ScrollRows(2);
        window.Navigate(Page.Home);
        window.Navigate(Page.NowPlaying);
        window.DrawWindow(canvas);
        check(
            window.NowPlayingScreen.FollowLyrics && window.NowPlayingScreen.LastLyricLine == 14,
            "reopening lyrics resumes following"
        );
        window.Player.IsSuspended = true;
        window.ScrollRows(-1);
        window.Player.SeekAsync(95300).GetAwaiter().GetResult();
        window.DrawWindow(canvas);
        check(
            window.NowPlayingScreen.FollowLyrics && window.NowPlayingScreen.LastLyricLine == 19,
            "seeking recalculates the line"
        );
        window.NowPlayingScreen.SongLyrics.Current = Lyrics.Parse("Text without times");
        window.DrawWindow(canvas);
        check(
            !window.NowPlayingScreen.LyricsTimer.Enabled
                && window.NowPlayingScreen.SongLyrics.Current.Times.Length == 0,
            "text without timestamps is never followed"
        );
        window.Navigate(Page.Home);
        window.StreamCountsScreen.Timer.Dispose();
        window.SearchScreen.Timer.Dispose();
        window._titleTimer.Dispose();
        window.NowPlayingScreen.LyricsTimer.Dispose();
        window.DisposeGraphics();
    }
}
