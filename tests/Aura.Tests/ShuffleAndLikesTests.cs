namespace Aura;

internal sealed partial class MainWindow
{
    private sealed class FakeShuffleServer : HttpMessageHandler
    {
        internal bool Saved;
        internal bool Fail;
        internal int Plays;
        internal JsonNode Sent;
        internal string PartialQueueId;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = request.RequestUri.PathAndQuery;
            string data = "";
            if (path == "/v1/me/library/contains?uris=spotify%3Atrack%3Aa")
                data = Saved ? "[true]" : "[false]";
            else if (path == "/v1/me/library?uris=spotify%3Atrack%3Aa")
            {
                if (Fail)
                    return Task.FromResult(
                        new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden)
                    );
                Saved = request.Method == HttpMethod.Put;
                if (!Saved && request.Method != HttpMethod.Delete)
                    throw new Exception("Unexpected method");
            }
            else if (path == "/v1/me/player/play")
            {
                // Resuming sends no list.
                Sent =
                    request.Content == null
                        ? null
                        : JsonNode.Parse(
                            request.Content.ReadAsStringAsync(cancellationToken).Result
                        );
                Plays++;
            }
            else if (path == "/v1/me/player/queue" && PartialQueueId != null)
                data =
                    """{"currently_playing":{"uri":"spotify:track:a","name":"A"},"queue":[{"uri":"PARTIAL","name":"P"}]}""".Replace(
                        "PARTIAL",
                        PartialQueueId
                    );
            else if (path == "/v1/me/player/queue")
                data =
                    """{"currently_playing":{"uri":"spotify:track:a","name":"A"},"queue":[{"uri":"spotify:track:old","name":"Old"}]}""";
            else if (path == "/v1/me/tracks?limit=50&offset=0")
                data =
                    """{"items":[{"track":{"uri":"spotify:track:b","name":"B"}},{"track":{"uri":"spotify:track:c","name":"C"}}]}""";
            else if (path == "/v1/playlists/one/items?limit=50&offset=0")
                data = """{"items":[{"item":{"uri":"spotify:track:d","name":"D"}}]}""";
            else if (path.StartsWith("/v1/me/top/tracks?") || path.StartsWith("/v1/search?"))
                data = """{"items":[]}""";
            else if (path == "/v1/me/player")
                return Task.FromResult(
                    FakePlaybackServer.State(
                        Sent?["uris"]?[GetNumber(Sent["offset"], "position")]?.ToString()
                            ?.Split(':')
                            .Last()
                            ?? "a"
                    )
                );
            else
                throw new Exception("Unexpected test route " + path);
            return Task.FromResult(
                new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(data),
                }
            );
        }
    }

    private void TestShuffleAndLikes(string dir, Action<bool, string> check)
    {
        FakeShuffleServer mock = new FakeShuffleServer();
        using MainWindow window = new MainWindow(true, false, new SpotifyClient(mock));
        Song T(string id) => new("spotify:track:" + id, id, id, 210000);
        var track = T("a");
        window.Player.SetPlaybackState(track, 23000, false);
        window.ToggleLikeAsync(track).GetAwaiter().GetResult();
        check(
            mock.Saved && (window.LikedSongs.FindSavedEdition(track) != null),
            "save the selected track"
        );
        window.Page = Page.Liked;
        window.Tracks.Add(track);
        window.TrackOffset = 1;
        mock.Fail = true;
        try
        {
            window.ToggleLikeAsync(track).GetAwaiter().GetResult();
        }
        catch (InvalidOperationException) { }
        check(
            mock.Saved
                && (window.LikedSongs.FindSavedEdition(track) != null)
                && window.Tracks.Count == 1
                && !window.LikedSongs.IsSaving(track),
            "keep the heart if Spotify rejects the change"
        );
        mock.Fail = false;
        window.ToggleLikeAsync(track).GetAwaiter().GetResult();
        check(
            !mock.Saved
                && !(window.LikedSongs.FindSavedEdition(track) != null)
                && window.Tracks.Count == 0
                && window.TrackOffset == 0,
            "remove from Liked and adjust paging"
        );
        window.Page = Page.Home;
        window.Player.Upcoming.AddRange([T("b"), T("c"), track, T("d"), T("b")]);
        window.QueuePanel.ShuffleAsync().GetAwaiter().GetResult();
        check(
            window.OpenOverlay == Overlay.Queue
                && mock.Plays == 0
                && window.Player.PendingShuffle.Count == 3
                && !window.Player.IsPlaying,
            "shuffle while paused starts no audio and excludes duplicates and the current track"
        );
        window.Player.TogglePlaybackAsync().GetAwaiter().GetResult();
        check(
            mock.Plays == 1
                && window.Player.IsPlaying
                && window.Player.PendingShuffle.Count == 3
                && mock.Sent == null,
            "resuming does not load the song again, and the new queue waits"
        );
        bool distinct = true;
        for (int i = 0; i < 18; i++)
        {
            string first = window.Player.Upcoming[0].Id;
            window.QueuePanel.ShuffleAsync().GetAwaiter().GetResult();
            distinct &= first != window.Player.Upcoming[0].Id && window.Player.Upcoming.Count == 3;
        }
        check(
            distinct && mock.Plays == 1,
            "18 clicks in a row each change the first queued track without touching the music"
        );
        window.Player.ReadQueueAsync(true).GetAwaiter().GetResult();
        check(
            window.Player.Upcoming.Count == 3 && window.Player.Upcoming[0].Title != "Old",
            "ignore Spotify's old queue while confirming"
        );
        var added = T("z");
        window.Player.AddToQueueAsync(added).GetAwaiter().GetResult();
        check(
            window.Player.Upcoming[0].Id == added.Id && mock.Plays == 1,
            "a song added while the queue waits goes first"
        );
        window.Player.CheckPendingQueue();
        check(!window.Player.IsAwaitingTrackEnd, "the queue waits while the song goes on");
        var expected = window.Player.Upcoming.Select(song => song.Id).ToList();
        window.Player.SetPlaybackState(track, 209700, true);
        window.Player.RepeatMode = Player.RepeatTrack;
        window.Player.CheckPendingQueue();
        bool repeats = !window.Player.IsAwaitingTrackEnd;
        window.Player.RepeatMode = 0;
        window.Player.SleepMinutes = Player.SleepAfterTrack;
        window.Player.CheckPendingQueue();
        check(
            repeats && !window.Player.IsAwaitingTrackEnd,
            "a repeated song and the sleep timer keep the queue waiting"
        );
        window.Player.SleepMinutes = 0;
        window.Player.CheckPendingQueue();
        check(
            Eventually(() => !window.Player.IsAwaitingTrackEnd && !window.Player.IsSendingCommand)
                && mock.Plays == 2
                && mock.Sent["uris"]
                    .AsArray()
                    .Select(uri => uri.ToString())
                    .SequenceEqual([track.Id, .. expected])
                && GetNumber(mock.Sent["offset"], "position") == 1
                && mock.Sent["position_ms"] == null
                && window.Player.CurrentTrack.Id == expected[0]
                && window.Player.Upcoming.Select(song => song.Id).SequenceEqual(expected.Skip(1)),
            "the shuffled queue starts when the song ends"
        );
        window.Player.PendingChange = null;
        window.Player.SetPlaybackState(track, 23000, true);
        window.QueuePanel.ShuffleAsync().GetAwaiter().GetResult();
        string first2 = window.Player.Upcoming[0].Id;
        window.Player.SkipTrackAsync(1).GetAwaiter().GetResult();
        check(
            mock.Plays == 3 && mock.Sent["uris"][1].ToString() == first2,
            "Next goes to the first shuffled song"
        );
        window.Player.PendingChange = null;
        window.Player.SetPlaybackState(track, 209000, true);
        window.QueuePanel.ShuffleAsync().GetAwaiter().GetResult();
        check(
            window.Player.HasMissedTrackEnd(T("old")) && !window.Player.HasMissedTrackEnd(track),
            "notice that Spotify went on with the old queue"
        );
        window.Player.PositionMs = 23000;
        window.Player.PositionUpdatedAt = NowMs;
        check(
            !window.Player.HasMissedTrackEnd(T("old")),
            "a song changed elsewhere is not taken for the end of this one"
        );
        window.Page = Page.Playlist;
        window.CurrentItem = new("other", "Other");
        var chosen = window.Player.Upcoming[1];
        window.Player.PlayFromQueueAsync(chosen, 1).GetAwaiter().GetResult();
        check(
            mock.Sent["uris"][0].ToString() == chosen.Id && mock.Sent["context_uri"] == null,
            "playing from the queue ignores the playlist open behind it"
        );
        window.Library.Playlists.Items.Add(new("one", "One"));
        window.ToggleOverlay(Overlay.Dj);
        window.Dj.StartAsync(false).GetAwaiter().GetResult();
        check(
            window.Player.Source.Name == "Aura DJ"
                && window.Player.Source.Items.Count == 2
                && window.OpenOverlay == Overlay.None
                && window.Notices.Text == "Mix ready",
            "the DJ combines liked tracks and playlists and offers the queue"
        );
        var folder = Path.Combine(dir, "art");
        using var mem = new MemoryStream();
        DemoCovers.Create(0).Save(mem, System.Drawing.Imaging.ImageFormat.Png);
        var bytes = mem.ToArray();
        CoverCache.Write(folder, "one", bytes, bytes.Length);
        using var cached = CoverCache.Read(folder, "one");
        check(cached != null && cached.Width <= 224, "read a cover back from disk");
        CoverCache.Write(folder, "two", bytes, bytes.Length);
        check(Directory.GetFiles(folder, "*.cover").Length == 1, "cover cache size limit");
        CoverCache.Write(folder, "bad", [0, 0, 0, 0]);
        check(CoverCache.Read(folder, "bad") == null, "ignore damaged images");
        for (int i = 0; i < 60; i++)
        {
            var id = "art" + i;
            window.CoverStore.Pictures.Add(id, new Bitmap(4, 4));
            window.CoverStore.CoverUsage[id] = i;
            if (i < 16)
                window.CoverStore.VisibleCovers.Add(id);
        }
        window.CoverStore.Trim();
        check(
            window.CoverStore.Pictures.Count == CoverStore.MaxCoversInMemory
                && window.CoverStore.VisibleCovers.All(window.CoverStore.Pictures.ContainsKey),
            "keep the 16 visible covers when evicting old ones"
        );
        window.DisposeGraphics();
    }
}
