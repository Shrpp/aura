namespace Aura;

/// <summary>The lyrics are read without a window or the Internet.</summary>
internal static class LyricsReaderTests
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        var answers = new Dictionary<string, TaskCompletionSource<LyricsClient.Result>>
        {
            ["first"] = new(),
            ["second"] = new(),
            ["silent"] = new(),
            ["broken"] = new(),
        };
        using var reader = new LyricsReader((track, _, _) => answers[track.Id].Task);
        int changes = 0;
        reader.Changed += () => changes++;

        var first = reader.LoadAsync(CreateTrack("first"), false);
        bool wasLoading = reader.IsLoading && changes == 1;
        var second = reader.LoadAsync(CreateTrack("second"), false);
        answers["second"].SetResult(new(Lyrics.Parse("[00:01.00]Second song"), false));
        await second;
        answers["first"].SetResult(new(Lyrics.Parse("[00:01.00]First song"), false));
        await first;
        check(
            wasLoading
                && reader.State == LyricsState.Found
                && reader.TrackId == "second"
                && reader.Current.Lines[0] == "Second song",
            "a late answer never replaces the lyrics of the current song"
        );

        var silent = reader.LoadAsync(CreateTrack("silent"), false);
        answers["silent"].SetResult(new(new(), true));
        await silent;
        bool isInstrumental = reader.State == LyricsState.Instrumental;
        var broken = reader.LoadAsync(CreateTrack("broken"), false);
        answers["broken"].SetException(new HttpRequestException());
        await broken;
        check(
            isInstrumental && reader.State == LyricsState.Failed,
            "lyrics tell an instrumental song from a failed search"
        );
    }

    private static Song CreateTrack(string id) => new(id, "Title", "Artist", 1000);
}
