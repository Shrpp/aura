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
        window._inputBox.Text = "l";
        Pump(2200, () => fake.Queries.Count > 0);
        check(
            fake.Queries.SequenceEqual(new[] { "l" }) && window._isLoadingTracks,
            "automatic search from the first letter"
        );
        window._inputBox.Text = "lu";
        window._inputBox.Text = "lun";
        window._inputBox.Text = "moon";
        Pump(2200, () => window._tracks.Count > 0);
        check(
            fake.Queries.SequenceEqual(new[] { "l", "moon" })
                && window._tracks.Single().Title == "moon"
                && fake.OldToken.IsCancellationRequested,
            "group fast typing and cancel the earlier request"
        );
        fake.Delayed.SetResult(FakeLiveSearchServer.Results("old"));
        Pump(120, () => false);
        check(
            window._tracks.Single().Title == "moon" && window.ToastText == "",
            "an old reply does not overwrite the new result"
        );
        window._inputBox.Text = "mún";
        Pump(2000, () => window._tracks.Count > 0);
        check(
            window._tracks.Single().Title == "mún",
            "update when deleting, pasting or typing accents"
        );
        window._inputBox.Text = "other";
        window.SubmitSearchAsync().GetAwaiter().GetResult();
        int count = fake.Queries.Count;
        Pump(260, () => false);
        check(
            fake.Queries.Count == count && window._tracks.Single().Title == "other",
            "Enter prevents a second automatic query"
        );
        window._inputBox.Text = "b";
        window._inputBox.Clear();
        Pump(260, () => false);
        check(
            fake.Queries.Count == count && window._tracks.Count == 0 && !window._isLoadingTracks,
            "clearing the box sends no empty query"
        );
        window._inputBox.Text = "abandoned";
        window.Navigate(Page.Home);
        Pump(260, () => false);
        check(
            fake.Queries.Count == count && !window._searchTimer.Enabled,
            "leaving Search stops the pending query"
        );
        window._currentTrack = new(
            "spotify:track:largo",
            "On the long way back along the coast · Extended test edition",
            "April Moon",
            189000
        );
        window._motion.IsEnabled = true;
        window._positionMs = 73000;
        window._positionUpdatedAt = NowMs;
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
        window._trackChangedAt = NowMs - 5000;
        foreach (TitleMarquee marquee in window._titleMarquees)
            marquee.StartedAt = NowMs - 3700;
        window.DrawWindow(canvas);
        bmp.Save(Path.Combine(dir, "long-title.png"), System.Drawing.Imaging.ImageFormat.Png);
        window._motion.IsEnabled = false;
        window.DrawWindow(canvas);
        check(
            !player.IsScrolling && !window._titleTimer.Enabled,
            "respect the Windows reduced motion setting"
        );
        window.Navigate(Page.NowPlaying);
        window._songLyrics.Current = Lyrics.Parse(
            string.Join(
                "\n",
                Enumerable
                    .Range(0, 60)
                    .Select(i => $"[{i / 12:00}:{i % 12 * 5:00}.00] Test text {i + 1}")
            )
        );
        window.DrawWindow(canvas);
        check(
            window._followLyrics && window._lastLyricLine == 14 && window._scroll > 0,
            "follow the current line when lyrics open"
        );
        TestLyricsStart(check, dir);
        LyricsReaderTests.RunAsync(check).GetAwaiter().GetResult();
        ItemListTests.RunAsync(check).GetAwaiter().GetResult();
        TestMiniLyrics(check, dir);
        TestPalette(check, dir);
        TestSearchBoxAndKeys(check, dir);
        TestFullScreen(check, dir);
        window.ScrollRows(-2);
        check(!window._followLyrics && window._lyricsTimer.Enabled, "temporary manual scroll");
        window._resumeFollowAt = NowMs - 1;
        window.DrawWindow(canvas);
        check(
            window._followLyrics && window._lastLyricLine == 14,
            "return to the current line without any button"
        );
        window.ScrollRows(2);
        window.Navigate(Page.Home);
        window.Navigate(Page.NowPlaying);
        window.DrawWindow(canvas);
        check(
            window._followLyrics && window._lastLyricLine == 14,
            "reopening lyrics resumes following"
        );
        window._isSuspended = true;
        window.ScrollRows(-1);
        window.SeekAsync(95300).GetAwaiter().GetResult();
        window.DrawWindow(canvas);
        check(window._followLyrics && window._lastLyricLine == 19, "seeking recalculates the line");
        window._songLyrics.Current = Lyrics.Parse("Text without times");
        window.DrawWindow(canvas);
        check(
            !window._lyricsTimer.Enabled && window._songLyrics.Current.Times.Length == 0,
            "text without timestamps is never followed"
        );
        window.Navigate(Page.Home);
        window._streamTimer.Dispose();
        window._searchTimer.Dispose();
        window._titleTimer.Dispose();
        window._lyricsTimer.Dispose();
        window.DisposeGraphics();
    }
}
