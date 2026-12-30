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
        window.SetPlaybackState(track, 23000, false);
        window.ToggleLikeAsync(track).GetAwaiter().GetResult();
        check(
            mock.Saved && (window._likedSongs.FindSavedEdition(track) != null),
            "save the selected track"
        );
        window._page = Page.Liked;
        window._tracks.Add(track);
        window._trackOffset = 1;
        mock.Fail = true;
        try
        {
            window.ToggleLikeAsync(track).GetAwaiter().GetResult();
        }
        catch (InvalidOperationException) { }
        check(
            mock.Saved
                && (window._likedSongs.FindSavedEdition(track) != null)
                && window._tracks.Count == 1
                && !window._likedSongs.IsSaving(track),
            "keep the heart if Spotify rejects the change"
        );
        mock.Fail = false;
        window.ToggleLikeAsync(track).GetAwaiter().GetResult();
        check(
            !mock.Saved
                && !(window._likedSongs.FindSavedEdition(track) != null)
                && window._tracks.Count == 0
                && window._trackOffset == 0,
            "remove from Liked and adjust paging"
        );
        window._page = Page.Home;
        window._upcoming.AddRange([T("b"), T("c"), track, T("d"), T("b")]);
        window.ShuffleQueueAsync().GetAwaiter().GetResult();
        check(
            window._overlay == Overlay.Queue
                && mock.Plays == 0
                && window._pendingShuffle.Count == 3
                && !window._isPlaying,
            "shuffle while paused starts no audio and excludes duplicates and the current track"
        );
        window.TogglePlaybackAsync().GetAwaiter().GetResult();
        check(
            mock.Plays == 1
                && window._isPlaying
                && window._pendingShuffle.Count == 3
                && mock.Sent == null,
            "resuming does not load the song again, and the new queue waits"
        );
        bool distinct = true;
        for (int i = 0; i < 18; i++)
        {
            string first = window._upcoming[0].Id;
            window.ShuffleQueueAsync().GetAwaiter().GetResult();
            distinct &= first != window._upcoming[0].Id && window._upcoming.Count == 3;
        }
        check(
            distinct && mock.Plays == 1,
            "18 clicks in a row each change the first queued track without touching the music"
        );
        window.ReadQueueAsync(true).GetAwaiter().GetResult();
        check(
            window._upcoming.Count == 3 && window._upcoming[0].Title != "Old",
            "ignore Spotify's old queue while confirming"
        );
        var added = T("z");
        window.AddToQueueAsync(added).GetAwaiter().GetResult();
        check(
            window._upcoming[0].Id == added.Id && mock.Plays == 1,
            "a song added while the queue waits goes first"
        );
        window.CheckPendingQueue();
        check(!window._isAwaitingTrackEnd, "the queue waits while the song goes on");
        var expected = window._upcoming.Select(song => song.Id).ToList();
        window.SetPlaybackState(track, 209700, true);
        window._repeatMode = RepeatTrack;
        window.CheckPendingQueue();
        bool repeats = !window._isAwaitingTrackEnd;
        window._repeatMode = 0;
        window._sleepMinutes = SleepAfterTrack;
        window.CheckPendingQueue();
        check(
            repeats && !window._isAwaitingTrackEnd,
            "a repeated song and the sleep timer keep the queue waiting"
        );
        window._sleepMinutes = 0;
        window.CheckPendingQueue();
        check(
            Eventually(() => !window._isAwaitingTrackEnd && !window._isSendingCommand)
                && mock.Plays == 2
                && mock.Sent["uris"]
                    .AsArray()
                    .Select(uri => uri.ToString())
                    .SequenceEqual([track.Id, .. expected])
                && GetNumber(mock.Sent["offset"], "position") == 1
                && mock.Sent["position_ms"] == null
                && window._currentTrack.Id == expected[0]
                && window._upcoming.Select(song => song.Id).SequenceEqual(expected.Skip(1)),
            "the shuffled queue starts when the song ends"
        );
        window._pendingChange = null;
        window.SetPlaybackState(track, 23000, true);
        window.ShuffleQueueAsync().GetAwaiter().GetResult();
        string first2 = window._upcoming[0].Id;
        window.SkipTrackAsync(1).GetAwaiter().GetResult();
        check(
            mock.Plays == 3 && mock.Sent["uris"][1].ToString() == first2,
            "Next goes to the first shuffled song"
        );
        window._pendingChange = null;
        window.SetPlaybackState(track, 209000, true);
        window.ShuffleQueueAsync().GetAwaiter().GetResult();
        check(
            window.HasMissedTrackEnd(T("old")) && !window.HasMissedTrackEnd(track),
            "notice that Spotify went on with the old queue"
        );
        window._positionMs = 23000;
        window._positionUpdatedAt = NowMs;
        check(
            !window.HasMissedTrackEnd(T("old")),
            "a song changed elsewhere is not taken for the end of this one"
        );
        window._page = Page.Playlist;
        window._currentItem = new("other", "Other");
        var chosen = window._upcoming[1];
        window.PlayFromQueueAsync(chosen, 1).GetAwaiter().GetResult();
        check(
            mock.Sent["uris"][0].ToString() == chosen.Id && mock.Sent["context_uri"] == null,
            "playing from the queue ignores the playlist open behind it"
        );
        window._library.Playlists.Items.Add(new("one", "One"));
        window.ToggleOverlay(Overlay.Dj);
        window.StartDjAsync(false).GetAwaiter().GetResult();
        check(
            window._playbackSource.Name == "Aura DJ"
                && window._playbackSource.Items.Count == 2
                && window._overlay == Overlay.None
                && window.ToastText == "Mix ready",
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
            window._covers.Add(id, new Bitmap(4, 4));
            window._coverUsage[id] = i;
            if (i < 16)
                window._visibleCovers.Add(id);
        }
        window.TrimCovers();
        check(
            window._covers.Count == MaxCoversInMemory
                && window._visibleCovers.All(window._covers.ContainsKey),
            "keep the 16 visible covers when evicting old ones"
        );
        window.DisposeGraphics();
    }
}
