using System.Net;

namespace Aura;

/// <summary>The services with lyrics, one after another. Nothing here uses the Internet.</summary>
internal static class LyricsFinderTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(80);
    private static readonly LyricsResult Timed = CreateResult("[00:01.00]One\n[00:03.00]Two");
    private static readonly LyricsResult Plain = CreateResult("One\nTwo");
    private static readonly Song Track = CreateTrack(1);

    private sealed class FakeProvider(Func<Song, CancellationToken, Task<LyricsResult>> answer)
        : ILyricsProvider
    {
        internal int Calls;

        internal FakeProvider(LyricsResult result)
            : this((_, _) => Task.FromResult(result)) { }

        internal FakeProvider(Exception error)
            : this((_, _) => Task.FromException<LyricsResult>(error)) { }

        public Task<LyricsResult> FindAsync(
            Song track,
            bool acceptsOtherVersions,
            CancellationToken cancellationToken
        )
        {
            Interlocked.Increment(ref Calls);
            return answer(track, cancellationToken);
        }
    }

    private sealed class FakeService(Func<string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        internal readonly List<string> Addresses = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Addresses.Add(request.RequestUri.AbsoluteUri);
            return Task.FromResult(answer(request.RequestUri.AbsoluteUri));
        }
    }

    internal static async Task RunAsync(Action<bool, string> check)
    {
        await TestOrderAsync(check);
        await TestFailuresAsync(check);
        await TestCancellationAsync(check);
        await TestMemoryAsync(check);
        TestEditions(check);
        TestFormats(check);
        await TestServicesAsync(check);
    }

    private static async Task TestOrderAsync(Action<bool, string> check)
    {
        var first = new FakeProvider(Timed);
        var second = new FakeProvider(Timed);
        var found = await FindAsync(first, second);
        check(
            found.Lyrics.Times.Length == 2 && first.Calls == 1 && second.Calls == 0,
            "timed lyrics from the first service stop the search"
        );

        found = await FindAsync(new FakeProvider(LyricsResult.None), second);
        check(
            found.Lyrics.Times.Length == 2 && second.Calls == 1,
            "a song that the first service does not have is looked for in the next one"
        );

        found = await FindAsync(new FakeProvider(Plain), second);
        bool isReplaced = found.Lyrics.Times.Length == 2;
        var third = new FakeProvider(CreateResult("Other text"));
        found = await FindAsync(new FakeProvider(Plain), third);
        check(
            isReplaced && third.Calls == 1 && found.Lyrics.Lines.SequenceEqual(["One", "Two"]),
            "timed lyrics replace plain text, and other plain text does not"
        );

        var instrumental = new LyricsResult(new(), true);
        var last = new FakeProvider(Timed);
        found = await FindAsync(new FakeProvider(instrumental), last);
        check(found.IsInstrumental && last.Calls == 0, "an instrumental song stops the search");

        found = await FindAsync(
            new FakeProvider(CreateResult("[00:01.00]One\n[09:00.00]Two")),
            new FakeProvider(CreateResult("[00:00.00]One\n[00:00.00]Two"))
        );
        check(
            found.Lyrics.Times.Length == 0 && found.Lyrics.Lines.Length == 2,
            "timings that do not fit the song are only used as text"
        );

        found = await FindAsync(
            new FakeProvider(LyricsResult.None),
            new FakeProvider(LyricsResult.None)
        );
        check(
            found == LyricsResult.None || found.Lyrics.Lines.Length == 0 && !found.IsInstrumental,
            "without results in any service there are no lyrics and no error"
        );
    }

    private static async Task TestFailuresAsync(Action<bool, string> check)
    {
        var found = await FindAsync(
            new FakeProvider(new HttpRequestException()),
            new FakeProvider(Timed)
        );
        check(found.Lyrics.Times.Length == 2, "a service that is down gives way to the next one");

        // This one ignores the order to stop, as a blocked connection could do.
        var stuck = new FakeProvider((_, _) => new TaskCompletionSource<LyricsResult>().Task);
        long startedAt = Environment.TickCount64;
        found = await new LyricsFinder([stuck, new FakeProvider(Timed)], Short).FindAsync(
            Track,
            true,
            CancellationToken.None
        );
        check(
            found.Lyrics.Times.Length == 2 && Environment.TickCount64 - startedAt < 2000,
            "a service that never answers is left in time"
        );

        var unreached = new FakeProvider(Timed);
        bool hasFailed = await FailsAsync(
            new LyricsFinder([stuck, unreached], TimeSpan.FromSeconds(30), Short)
        );
        check(hasFailed && unreached.Calls == 0, "the whole search has a limit too");

        check(
            await FailsAsync(
                new LyricsFinder([
                    new FakeProvider(new HttpRequestException()),
                    new FakeProvider(LyricsResult.None),
                ])
            ),
            "a connection error is not taken for a song without lyrics"
        );
        found = await FindAsync(
            new FakeProvider(Plain),
            new FakeProvider(new HttpRequestException())
        );
        check(found.Lyrics.Lines.Length == 2, "plain text is better than an error");

        var limited = new FakeProvider(new LyricsLimitException(TimeSpan.FromMinutes(1)));
        var next = new FakeProvider(Timed);
        var finder = new LyricsFinder([limited, next]);
        await finder.FindAsync(CreateTrack(1), true, CancellationToken.None);
        await finder.FindAsync(CreateTrack(2), true, CancellationToken.None);
        check(
            limited.Calls == 1 && next.Calls == 2,
            "a service that asks for a pause is not asked again until it ends"
        );

        var service = new FakeService(_ =>
        {
            var reply = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            reply.Headers.RetryAfter = new(TimeSpan.FromSeconds(40));
            return reply;
        });
        TimeSpan wait = default;
        try
        {
            await new LrclibProvider(new(service)).FindAsync(Track, true, default);
        }
        catch (LyricsLimitException limit)
        {
            wait = limit.Wait;
        }
        check(
            wait == TimeSpan.FromSeconds(40) && service.Addresses.Count == 1,
            "the pause is the one that the service gives in Retry-After"
        );
    }

    private static async Task TestCancellationAsync(Action<bool, string> check)
    {
        var answers = new Dictionary<string, TaskCompletionSource<LyricsResult>>
        {
            ["1"] = new(),
            ["2"] = new(),
        };
        var stopped = new TaskCompletionSource();
        var slow = new FakeProvider(
            (track, token) =>
            {
                if (track.Id == "1")
                    token.Register(() => stopped.TrySetResult());
                return answers[track.Id].Task;
            }
        );
        var next = new FakeProvider(Timed);
        using var reader = new LyricsReader(new LyricsFinder([slow, next]).FindAsync);
        var first = reader.LoadAsync(CreateTrack(1), true);
        while (slow.Calls == 0)
            await Task.Delay(1);
        var second = reader.LoadAsync(CreateTrack(2), true);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        answers["2"].SetResult(CreateResult("[00:01.00]Second song"));
        await second;
        answers["1"].SetResult(CreateResult("[00:01.00]First song"));
        await first;
        check(
            reader.State == LyricsState.Found
                && reader.Current.Lines[0] == "Second song"
                && next.Calls == 0,
            "changing the song stops the search, asks nobody else and ignores the late answer"
        );

        int loading = 0;
        using var quiet = new LyricsReader(
            new LyricsFinder([
                new FakeProvider(new HttpRequestException()),
                new FakeProvider(Plain),
                new FakeProvider(Timed),
            ]).FindAsync
        );
        var states = new List<LyricsState>();
        quiet.Changed += () =>
        {
            states.Add(quiet.State);
            loading += quiet.IsLoading ? 1 : 0;
        };
        await quiet.LoadAsync(Track, true);
        check(
            loading == 1 && states.SequenceEqual([LyricsState.Loading, LyricsState.Found]),
            "the screen sees one search, without the errors on the way"
        );
    }

    private static async Task TestMemoryAsync(Action<bool, string> check)
    {
        var provider = new FakeProvider((_, _) => Task.FromResult(CreateLongResult()));
        var finder = new LyricsFinder([provider]);
        await finder.FindAsync(CreateTrack(0), true, CancellationToken.None);
        await finder.FindAsync(CreateTrack(0), true, CancellationToken.None);
        bool isReused = provider.Calls == 1;
        await finder.FindAsync(CreateTrack(0), false, CancellationToken.None);
        check(
            isReused && provider.Calls == 2,
            "going back to a song does not ask again, and changing the setting does"
        );

        for (int i = 1; i <= LyricsFinder.MaxRemembered; i++)
            await finder.FindAsync(CreateTrack(i), true, CancellationToken.None);
        long full = GC.GetTotalMemory(true);
        for (int i = 100; i < 300; i++)
            await finder.FindAsync(CreateTrack(i), true, CancellationToken.None);
        long after = GC.GetTotalMemory(true);
        Console.WriteLine(
            $"lyrics kept: {finder.RememberedCount}, growth after 200 songs: {(after - full) / 1024} KB"
        );
        check(
            finder.RememberedCount == LyricsFinder.MaxRemembered && after - full < 1024 * 1024,
            "the lyrics of old songs leave the memory"
        );

        int calls = 0;
        var recovering = new LyricsFinder([
            new FakeProvider(
                (_, _) =>
                    ++calls == 1
                        ? Task.FromException<LyricsResult>(new HttpRequestException())
                        : Task.FromResult(Timed)
            ),
        ]);
        bool hasFailed = await FailsAsync(recovering);
        var found = await recovering.FindAsync(Track, true, CancellationToken.None);
        check(hasFailed && found.Lyrics.Times.Length == 2, "an error is not remembered");
    }

    private static void TestEditions(Action<bool, string> check)
    {
        static bool IsSame(string title, string other, string album = "", string otherAlbum = "") =>
            LyricsMatch.IsSameSong(
                new("id", title, "Sail, Sol", 200000, Album: album),
                other,
                "Sail",
                otherAlbum,
                201
            );
        check(
            IsSame("Tide", "Tide (Remastered 2011)")
                && IsSame("Tide (feat. Sol)", "TIDÉ")
                && IsSame("Live Forever", "Live Forever")
                && IsSame("Tide", "Tide", "Live Through This")
                && IsSame("Tide - Live", "Tide (Live at the Pier)")
                && IsSame("Tide - Sol Remix", "Tide (Sol Remix)"),
            "remasters and guests share the lyrics of a song"
        );
        check(
            !IsSame("Tide", "Tide (Live)")
                && !IsSame("Tide - Acoustic", "Tide")
                && !IsSame("Tide", "Tide - Sol Remix")
                && !IsSame("Tide - Sol Remix", "Tide - Moon Remix")
                && !IsSame("Tide", "Tide (Sped Up)")
                && !IsSame("Tide", "Tide", "Sea", "Live at the Pier")
                && !IsSame("Tide", "Tides"),
            "live, acoustic, remixed and sped up editions do not mix with the original"
        );
        check(
            !LyricsMatch.IsSameSong(Track, "Title", "Artist", "", 230)
                && !LyricsMatch.IsSameSong(Track, "Title", "Someone", "", 200),
            "the artist and the length have to match"
        );
    }

    private static void TestFormats(Action<bool, string> check)
    {
        var enhanced = Lyrics.Parse(
            "[offset:100]\n[00:01.00]<00:01.00>The <00:01.40>tide<00:01.90>\n"
                + "[00:03.00] <00:03.00> goes <00:03.50> out\n[00:09.00]No marks"
        );
        check(
            enhanced.Lines.SequenceEqual(["The tide", "goes out", "No marks"])
                && enhanced.Times.SequenceEqual([900, 2900, 8900])
                && enhanced
                    .Words[0]
                    .SequenceEqual([new("The ", 900, 1300), new("tide", 1300, 1800)])
                && enhanced
                    .Words[1]
                    .SequenceEqual([new("goes ", 2900, 3400), new("out", 3400, 5400)])
                && enhanced.Words[2].Length == 0,
            "read the word timings of Enhanced LRC"
        );
        check(Lyrics.Parse("[00:01.00]One").Words.Length == 0, "common LRC has no word timings");

        var ttml = TtmlLyrics.Parse(
            """
            <tt xmlns="http://www.w3.org/ns/ttml" xmlns:ttm="http://www.w3.org/ns/ttml#metadata"><body><div>
            <p begin="00:05.000" end="00:06.000">Second line</p>
            <p begin="1.5s" end="00:03.000"><span begin="00:01.500" end="00:02.000">The</span> <span begin="00:02.000" end="00:03.000">tide</span><span ttm:role="x-translation">La marea</span></p>
            </div></body></tt>
            """
        );
        check(
            ttml.Lines.SequenceEqual(["The tide", "Second line"])
                && ttml.Times.SequenceEqual([1500, 5000])
                && ttml.Words[0].SequenceEqual([new("The ", 1500, 2000), new("tide", 2000, 3000)])
                && ttml.Words[1].Length == 0,
            "read the lines and the words of TTML without its translations"
        );
        bool isRejected = false;
        try
        {
            TtmlLyrics.Parse("<!DOCTYPE tt [<!ENTITY a \"b\">]><tt><p begin=\"1s\">&a;</p></tt>");
        }
        catch (System.Xml.XmlException)
        {
            isRejected = true;
        }
        check(isRejected, "a lyrics file cannot define entities");
    }

    private static async Task TestServicesAsync(Action<bool, string> check)
    {
        const string id = "spotify:track:0123456789abcdefghijkl";
        var track = Track with { Id = id };
        var lrclib = new FakeService(address =>
            address.Contains("/get?")
                ? Reply("""{"trackName":"Title","plainLyrics":"Plain"}""")
                : Reply(
                    """
                    [{"trackName":"Title (Live)","artistName":"Artist","duration":200,"syncedLyrics":"[00:01.00]Wrong"},
                     {"trackName":"Title","artistName":"Artist","duration":200,"syncedLyrics":"[00:01.00]Right"}]
                    """
                )
        );
        var found = await new LrclibProvider(new(lrclib)).FindAsync(track, true, default);
        check(
            found.Lyrics.Lines[0] == "Right" && lrclib.Addresses.Count == 2,
            "LRCLIB looks for timed lyrics of the same edition when it only has the text"
        );

        var broken = new FakeService(address =>
            address.Contains("/get?")
                ? Reply("""{"trackName":"Title","plainLyrics":"Plain"}""")
                : new(HttpStatusCode.BadGateway)
        );
        found = await new LrclibProvider(new(broken)).FindAsync(track, true, default);
        check(found.Lyrics.Lines[0] == "Plain", "LRCLIB keeps the text if its search fails");

        const string entry =
            """{"trackName":"Title","artistName":"Artist","duration":200,"syncedLyrics":"[00:01.00]<00:01.00>One <00:01.50>two"}""";
        var karalyr = await new KaralyrProvider(new(new FakeService(_ => Reply(entry)))).FindAsync(
            track,
            true,
            default
        );
        var wrong = await new KaralyrProvider(
            new(new FakeService(_ => Reply(entry.Replace("Title", "Other"))))
        ).FindAsync(track, true, default);
        check(
            karalyr.Lyrics.Words[0].Length == 2 && wrong.Lyrics.Lines.Length == 0,
            "Karalyr, not active, gives words and only for the same song"
        );

        var files = new FakeService(address =>
            address.EndsWith("/0123456789abcdefghijkl.ttml")
                ? Reply("<tt><p begin=\"1s\" end=\"2s\">One</p></tt>")
                : new(HttpStatusCode.NotFound)
        );
        var amll = new AmllProvider(new(files));
        found = await amll.FindAsync(track, true, default);
        var missing = await amll.FindAsync(
            track with
            {
                Id = "spotify:track:zzzzzzzzzzzzzzzzzzzzzz",
            },
            true,
            default
        );
        await amll.FindAsync(track with { Id = "spotify:local:../file" }, true, default);
        check(
            found.Lyrics.Times.SequenceEqual([1000])
                && missing.Lyrics.Lines.Length == 0
                && files.Addresses.Count == 2,
            "AMLL, not active, finds the file by the identifier of the song"
        );
        check(
            LyricsFinder.CreateActiveProviders() is [LrclibProvider],
            "only the authorised services are active"
        );
    }

    private static Task<LyricsResult> FindAsync(params ILyricsProvider[] providers) =>
        new LyricsFinder(providers).FindAsync(Track, true, CancellationToken.None);

    private static async Task<bool> FailsAsync(LyricsFinder finder)
    {
        try
        {
            await finder.FindAsync(Track, true, CancellationToken.None);
            return false;
        }
        catch (HttpRequestException)
        {
            return true;
        }
    }

    private static HttpResponseMessage Reply(string text) =>
        new(HttpStatusCode.OK) { Content = new StringContent(text) };

    private static LyricsResult CreateResult(string text) => new(Lyrics.Parse(text), false);

    private static LyricsResult CreateLongResult() =>
        CreateResult(
            string.Join(
                "\n",
                Enumerable
                    .Range(0, 80)
                    .Select(i =>
                        $"[{i / 60:00}:{i % 60:00}.00]"
                        + string.Concat(
                            Enumerable
                                .Range(0, 8)
                                .Select(word => $"<{i / 60:00}:{i % 60:00}.{word}0>word{word} ")
                        )
                    )
            )
        );

    private static Song CreateTrack(int number) =>
        new(number.ToString(), "Title", "Artist", 200000);
}
