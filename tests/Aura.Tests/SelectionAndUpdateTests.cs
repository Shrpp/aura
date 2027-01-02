using System.IO.Compression;
using System.Net;

namespace Aura;

internal sealed partial class MainWindow
{
    private void TestSelectionAndUpdates(Action<bool, string> check, string dir)
    {
        TestSelection(check);
        TestPlaylistOrder(check);
        TestRemovingCopies(check);
        TestLikedEditions(check);
        TestUpdate(check, dir);
        TestUpdateFeed(check, dir);
        TestSpotifyDown(check);
        TestOffline(check);
        TestSoloistSignature(check, dir);
    }

    private static MainWindow CreatePlaylistWindow(HttpMessageHandler server, string ids)
    {
        var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var mine = new MediaItem("mine", "Mia", Count: ids.Length, OwnerId: "me");
        window.PlaylistEditor.OwnUserId = "me";
        window.Library.Playlists.Items.Add(mine);
        window.Page = Page.Playlist;
        window.CurrentItem = mine;
        window.Tracks.AddRange(ids.Select(id => CreateListSong(id.ToString(), "T" + id)));
        window.TrackOffset = window.TrackListScreen.TrackTotal = ids.Length;
        return window;
    }

    private static void TestSelection(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = CreatePlaylistWindow(server, "abcdef");
        window.TrackListScreen.ClickShownTrack(1, Keys.Control);
        window.TrackListScreen.ClickShownTrack(3, Keys.Shift);
        window.TrackListScreen.ClickShownTrack(5, Keys.None);
        window.TrackListScreen.ClickShownTrack(2, Keys.Control);
        check(
            JoinIds(window.TrackListScreen.SelectedTracks) == "bdf" && server.Requests.Count == 0,
            "Ctrl, Shift and plain clicks choose songs without playing them"
        );
        Message message = default;
        window.ProcessCmdKey(ref message, Keys.Escape);
        check(
            window.TrackListScreen.SelectedIds.Count == 0 && window.Page == Page.Playlist,
            "Esc leaves the selection before the page"
        );
        window.ProcessCmdKey(ref message, Keys.Control | Keys.A);
        check(window.TrackListScreen.SelectedTracks.Count == 6, "Ctrl A chooses the whole list");
        window.Player.CurrentTrack = CreateListSong("x", "X");
        window.Player.Upcoming.AddRange(window.Tracks.Take(2));
        window.Player.Source = new("Aura DJ", null, []);
        window.PlaylistEditor.SaveQueueAsPlaylist();
        check(
            window.OpenOverlay == Overlay.NewPlaylist
                && JoinIds(window.PlaylistEditor.NewPlaylistTracks) == "xab"
                && window.InputBox.Text.StartsWith("Aura DJ · "),
            "the mix can be saved as a playlist, with a name ready"
        );
        window.CloseOverlay();
        window.Player.Source = new("Aura DJ", null, [.. window.Tracks.Take(4)]);
        window.ToggleOverlay(Overlay.Dj, false);
        window.ClientSize = new(1170, 758);
        using (var image = new Bitmap(1170, 758))
        using (var graphics = Graphics.FromImage(image))
            window.DrawWindow(graphics);
        window.Widgets.HitAreas.Last(area => area.Bounds.Height == 26).Action();
        check(
            window.OpenOverlay == Overlay.NewPlaylist
                && JoinIds(window.PlaylistEditor.NewPlaylistTracks) == "abcd"
                && window.InputBox.Text.StartsWith("Aura DJ · "),
            "the panel of the DJ saves the whole mix, also what already played"
        );
        window.DisposeGraphics();
    }

    private static void TestPlaylistOrder(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = CreatePlaylistWindow(server, "abcd");
        window.TrackListScreen.ListRowsTop = 0;
        window.PlayerTop = 700;
        window.TrackListScreen.StartListDrag(0);
        window.TrackListScreen.DragListRow(ScrollStep * 2.5f);
        window.TrackListScreen.FinishListDrag();
        check(
            JoinIds(window.Tracks) == "bcad" && !window.TrackListScreen.CanReorder,
            "a dragged song shows its new place at once"
        );
        server.Reply("""{"items":[{"item":{"uri":"spotify:track:a","name":"Ta"}}]}""");
        Eventually(() => server.Requests.Count == 2);
        server.Reply("""{"snapshot_id":"x"}""");
        check(
            Eventually(() => window.TrackListScreen.CanReorder)
                && server.Requests[0].Path == "/v1/playlists/mine/items?limit=1&offset=0"
                && server.Requests[1].Body
                    == """{"range_start":0,"insert_before":3,"range_length":1}""",
            "Spotify moves the same song"
        );
        window.TrackListScreen.MoveTrackBy(window.Tracks[3], -1);
        server.Reply("""{"items":[{"item":{"uri":"spotify:track:z","name":"Tz"}}]}""");
        check(
            Eventually(() => window.TrackListScreen.CanReorder)
                && JoinIds(window.Tracks) == "bcad"
                && server.Requests.Count == 3,
            "a playlist that changed elsewhere is not disordered"
        );
        window.TrackListScreen.ListView = new(Sort: ListSort.Title);
        bool allowsSorted = window.TrackListScreen.CanReorder;
        window.TrackListScreen.ListView = TrackListScreen.DefaultListView;
        window.TrackOffset++;
        check(
            !allowsSorted && !window.TrackListScreen.CanReorder,
            "only a complete list in its own order can be moved by position"
        );
        window.DisposeGraphics();
    }

    private static void TestRemovingCopies(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = CreatePlaylistWindow(server, "abcad");
        var playlist = window.CurrentItem;
        var chosen = window.Tracks.Take(2).ToList();
        window.RunAndReport(() => window.PlaylistEditor.RemoveFromPlaylistAsync(playlist, chosen));
        server.Reply("{}");
        bool wasRemoved = Eventually(() => window.Tracks.Count == 2);
        window.Notices.Current.Action();
        server.Reply("{}", HttpStatusCode.Created);
        Eventually(() => server.Requests.Count == 3);
        server.Reply("{}", HttpStatusCode.Created);
        check(
            wasRemoved
                && Eventually(() => JoinIds(window.Tracks) == "abcad")
                && server.Requests[1].Body
                    == """{"uris":["spotify:track:a","spotify:track:b"],"position":0}"""
                && server.Requests[2].Body == """{"uris":["spotify:track:a"],"position":3}""",
            "undo returns several songs and all their copies to their places"
        );
        window.DisposeGraphics();
    }

    private static void TestLikedEditions(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.LikedSongs.Editions = LikedSongs.GetEditions([
            CreateListSong("a", "One") with
            {
                Isrc = "ONE",
            },
        ]);
        var unknown = CreateListSong("b", "Two") with { Isrc = "TWO" };
        window.LikedSongs.CheckOtherEditionsAsync(unknown).Wait();
        check(
            server.Requests.Count == 0 && window.FindSavedEdition(unknown) == null,
            "a song that is not in the saved Liked needs no search"
        );
        var edition = CreateListSong("c", "One") with { Isrc = "ONE" };
        window.RunAndReport(() => window.LikedSongs.CheckOtherEditionsAsync(edition));
        server.Reply("[true]");
        check(
            Eventually(() => window.FindSavedEdition(edition) == "spotify:track:a")
                && server.Requests.Count == 1,
            "another edition is found on this PC and confirmed with Spotify"
        );
        window.DisposeGraphics();
        TestListedHearts(check);
    }

    private static void TestListedHearts(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var likes = new LikedSongs(new SpotifyClient(server), true, () => null, () => []);
        var liked = CreateListSong("a", "One") with { Isrc = "ONE" };
        Pump(likes.SaveAsync(1, [liked]));
        using var opened = new LikedSongs(new SpotifyClient(server), true, () => null, () => []);
        bool wasUnknown = opened.FindSavedEdition(liked) == null;
        Pump(opened.PrepareAsync());
        check(
            wasUnknown
                && opened.FindSavedEdition(liked with { Isrc = "" }) == liked.Id
                && opened.FindSavedEdition(CreateListSong("c", "One") with { Isrc = "ONE" })
                    == liked.Id
                && opened.FindSavedEdition(CreateListSong("b", "Two")) == null
                && server.Requests.Count == 0,
            "the hearts of the queue come from this PC and ask nothing to Spotify"
        );
        opened.Remember(liked, false);
        check(
            opened.FindSavedEdition(liked) == null,
            "what Spotify answered counts more than the list of this PC"
        );
        opened.ForgetSaved();

        var queue = Enumerable
            .Range(0, 60)
            .Select(i => CreateListSong("q" + i, "Queue " + i))
            .ToList();
        opened.AddListed([queue[0]]);
        var asking = opened.LoadQueueAsync(queue);
        Eventually(() => server.Requests.Count == 1);
        server.Reply(
            "["
                + string.Join(",", Enumerable.Range(1, 39).Select(i => i == 1 ? "true" : "false"))
                + "]"
        );
        Pump(asking);
        Pump(opened.LoadQueueAsync(queue));
        check(
            server.Requests.Count == 1
                && opened.FindSavedEdition(queue[0]) != null
                && opened.FindSavedEdition(queue[1]) != null
                && opened.FindSavedEdition(queue[2]) == null,
            "opening the queue asks once, and only for the songs that are not known"
        );
    }

    private sealed class FakeFeed : HttpMessageHandler
    {
        public readonly Dictionary<string, byte[]> Files = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                Files.TryGetValue(request.RequestUri.Segments[^1], out var data)
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(data),
                    }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
    }

    private static void TestUpdateFeed(Action<bool, string> check, string dir)
    {
        using var author = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        FakeFeed server = new FakeFeed();
        var feed = new UpdateFeed(
            server,
            "https://example.test/",
            Convert.ToBase64String(author.ExportSubjectPublicKeyInfo())
        );
        using var package = new MemoryStream();
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, true))
            foreach (string name in new[] { "Aura/Aura.exe", "Aura/../out.txt", "other.txt" })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("new");
            }
        server.Files["Aura.zip"] = package.ToArray();
        string hash = Convert.ToHexString(SHA256.HashData(package.ToArray()));
        void Describe(string version, ECDsa signer, string signedVersion = null)
        {
            byte[] text = UpdateFeed.GetSignedText(signedVersion ?? version, hash);
            string signature = Convert.ToBase64String(
                signer.SignData(text, HashAlgorithmName.SHA256)
            );
            server.Files["aura.json"] = JsonSerializer.SerializeToUtf8Bytes(
                new
                {
                    version,
                    sha256 = hash,
                    signature,
                }
            );
        }
        UpdateFeed.Release Find() => feed.FindNewAsync(new(1, 0, 0, 0)).GetAwaiter().GetResult();
        check(Find() == null, "without connection no version is offered");
        Describe("2.0.0.0", author);
        var release = Find();
        check(release?.Version == new Version(2, 0, 0, 0), "a signed new version is offered");
        Describe("1.0.0.0", author);
        bool offersOld = Find() != null;
        Describe("3.0.0.0", stranger);
        bool offersStranger = Find() != null;
        Describe("3.0.0.0", author, signedVersion: "2.0.0.0");
        check(
            !offersOld && !offersStranger && Find() == null,
            "old, foreign or altered versions are not offered"
        );
        string folder = Path.GetFullPath(Path.Combine(dir, "feed", "Aura-update"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "left.txt"), "");
        feed.DownloadAsync(release, folder).GetAwaiter().GetResult();
        check(
            Directory.GetFiles(folder).Select(Path.GetFileName).SequenceEqual(["Aura.exe"])
                && Directory.GetFiles(Path.GetDirectoryName(folder)).Length == 0
                && Directory.GetDirectories(Path.GetDirectoryName(folder)).Length == 1,
            "a download only writes the files of the app, inside its folder"
        );
        server.Files["Aura.zip"][^1] ^= 1;
        bool isRejected = false;
        try
        {
            feed.DownloadAsync(release, folder).GetAwaiter().GetResult();
        }
        catch (InvalidDataException)
        {
            isRejected = true;
        }
        check(
            isRejected && File.Exists(Path.Combine(folder, "Aura.exe")),
            "a package that changed on the way is rejected"
        );
        check(
            new UpdateFeed(server, "", "").FindNewAsync(new(1, 0)).GetAwaiter().GetResult() == null,
            "without an address Aura asks nobody"
        );
        using (var window = new MainWindow(true))
        {
            window.Updates.Feed = feed;
            // Last, because from here on this thread waits for its window.
            void Look()
            {
                var looking = window.Updates.LookAsync();
                while (!looking.IsCompleted)
                    Application.DoEvents();
                looking.GetAwaiter().GetResult();
            }
            Describe("3.0.0.0", stranger);
            Look();
            check(
                window.Updates.DescribeUpdate().StartsWith("Couldn't look")
                    && window.Updates.UpdateCheckedAt == null
                    && window.Updates.UpToDateAt == 0,
                "a false version counts as a failed check"
            );
            Describe("0.0.0.1", author);
            Look();
            check(
                window.Updates.DescribeUpdate().StartsWith("You have the latest")
                    && window.Updates.NewVersion == null
                    && window.Updates.UpToDateAt != 0
                    && window.Updates.NextFeedCheckAt > NowMs + 10 * 60 * 1000
                    && window.Updates.NextFeedCheckAt <= NowMs + Updates.FeedCheckMs,
                "the settings say that the version is the latest"
            );
            window.Updates.NewVersion = new(9, 1, 0, 0);
            check(
                window.Updates.DescribeUpdate().StartsWith("Aura 9.1.0 is ready"),
                "the settings offer the version that is ready"
            );
            window.Player.NextPollAt = NowMs + 60000;
            window.ConnectionPill.Show(Connection.Fine);
            check(
                window.ConnectionPill.State == Connection.Fine && window.Player.NextPollAt != 0,
                "with a connection the top bar says nothing"
            );
            window.ConnectionPill.Show(Connection.Offline);
            check(
                window.ConnectionPill.State == Connection.Offline,
                "the top bar says that there is no connection"
            );
            window.ConnectionPill.Show(Connection.Fine);
            check(
                window.ConnectionPill.State == Connection.Fine && window.Player.NextPollAt == 0,
                "when the connection comes back, Aura looks at the player at once"
            );
        }
    }

    private sealed class StatusServer : HttpMessageHandler
    {
        internal HttpStatusCode Status = HttpStatusCode.ServiceUnavailable;
        internal bool IsReachable = true;
        internal int Requests;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests++;
            return IsReachable
                ? Task.FromResult(
                    new HttpResponseMessage(Status) { Content = new StringContent("{}") }
                )
                : Task.FromException<HttpResponseMessage>(new HttpRequestException());
        }
    }

    private static void TestSpotifyDown(Action<bool, string> check)
    {
        var server = new StatusServer();
        var spotify = new SpotifyClient(server);
        using var window = new MainWindow(true, testApi: spotify);
        void Ask() => spotify.TrySendAsync("me").GetAwaiter().GetResult();
        Connection Look() => window.ConnectionPill.LookAtSpotifyAsync().GetAwaiter().GetResult();

        Ask();
        int sent = server.Requests;
        check(
            !spotify.SeemsDown && Look() == Connection.Fine && server.Requests == sent,
            "one failure of Spotify is not an outage"
        );
        server.Status = HttpStatusCode.NotFound;
        Ask();
        server.Status = HttpStatusCode.BadGateway;
        Ask();
        check(!spotify.SeemsDown, "an answer between two failures ends the count");
        server.IsReachable = false;
        Ask();
        sent = server.Requests;
        window.ConnectionPill.Show(Look());
        check(
            window.ConnectionPill.State == Connection.SpotifyDown && server.Requests == sent + 1,
            "after several failures Aura asks once more and says that Spotify is down"
        );
        check(
            Look() == Connection.SpotifyDown && server.Requests == sent + 1,
            "while it is down, Aura does not ask at every look"
        );
        server.IsReachable = true;
        server.Status = HttpStatusCode.OK;
        Ask();
        check(Look() == Connection.Fine, "the notice ends when Spotify answers");
    }

    private static void TestSoloistSignature(Action<bool, string> check, string dir)
    {
        string unsigned = typeof(AppUpdate).Assembly.Location;
        check(!CodeSignature.IsSignedBy(unsigned, "Spotify AB"), "a program without signature");
        string soloist = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "AuraSoloist",
            "soloist.exe"
        );
        // Windows takes seconds to read such a large program, and the rest does not need to wait.
        var signature = File.Exists(soloist)
            ? Task.Run(() => AcceptsOnlySpotifyAsync(soloist, dir))
            : null;
        TestLeftoverSoloist(check, dir);
        TestIconShapes(check);
        TestSoloistInstallation(check, dir, soloist);
        if (signature != null)
            check(
                signature.GetAwaiter().GetResult(),
                "only an intact Soloist signed by Spotify is accepted"
            );
    }

    private static async Task<bool> AcceptsOnlySpotifyAsync(string soloist, string dir)
    {
        string altered = Path.Combine(dir, "altered.exe");
        File.Copy(soloist, altered, true);
        using (var file = File.OpenWrite(altered))
        {
            file.Position = file.Length / 2;
            file.WriteByte(0x5a);
            file.WriteByte(0xa5);
        }
        bool[] accepted = await Task.WhenAll(
            Task.Run(() => CodeSignature.IsSignedBy(soloist, "Spotify AB")),
            Task.Run(() => CodeSignature.IsSignedBy(soloist, "Spotify")),
            Task.Run(() => CodeSignature.IsSignedBy(altered, "Spotify AB"))
        );
        File.Delete(altered);
        return accepted is [true, false, false];
    }

    /// <summary>Answers like the server of Spotify, or with an error when there is no file.</summary>
    private sealed class FakeDownload(byte[] file) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                file == null
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(file),
                    }
            );
    }

    /// <param name="signed">The real program, which only the PC of the maintainer has.</param>
    private static void TestSoloistInstallation(
        Action<bool, string> check,
        string dir,
        string signed
    )
    {
        string downloads = Path.GetFullPath(Path.Combine(dir, "downloads"));
        string installed = Path.GetFullPath(Path.Combine(dir, "programs", "Solo", "soloist.exe"));
        Directory.CreateDirectory(downloads);
        using var receiver = new SoloistReceiver(Path.Combine(dir, "solo-data"), installed);

        string Pack(string name, Action<ZipArchive> fill)
        {
            string file = Path.Combine(downloads, name);
            using (var archive = ZipFile.Open(file, ZipArchiveMode.Create))
                fill(archive);
            return file;
        }
        string InstallAndGetError(string file)
        {
            try
            {
                receiver.Install(file);
                return "";
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message;
            }
        }

        File.WriteAllText(Path.Combine(downloads, "soloist_half.zip"), "");
        string other = Pack("soloist_other.zip", archive => archive.CreateEntry("readme.txt"));
        check(
            receiver.FindDownload(downloads) == null
                && receiver.FindDownload(Path.Combine(dir, "nowhere")) == null
                && InstallAndGetError(other).Contains("x86_64"),
            "unfinished downloads and other files are not taken for Soloist"
        );
        string unsigned = Pack("soloist (1).zip", archive =>
            archive.CreateEntryFromFile(typeof(AppUpdate).Assembly.Location, "soloist.exe")
        );
        check(
            receiver.FindDownload(downloads) == Path.Combine(downloads, "soloist (1).zip")
                && InstallAndGetError(unsigned) != ""
                && !receiver.Installed
                && !Directory.Exists(Path.GetDirectoryName(installed) + "-new"),
            "a Soloist that Spotify did not sign is found but never installed"
        );
        string leftover = Path.GetDirectoryName(installed) + "-download.zip";
        bool IsRefused(byte[] answer)
        {
            try
            {
                Task.Run(() => receiver.DownloadAndInstallAsync(new FakeDownload(answer), _ => { }))
                    .GetAwaiter()
                    .GetResult();
                return false;
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
            {
                return !receiver.Installed && !File.Exists(leftover);
            }
        }
        check(
            IsRefused(null) && IsRefused([1, 2, 3]) && IsRefused(File.ReadAllBytes(unsigned)),
            "a failed, broken or unsigned download leaves nothing behind"
        );
        File.Delete(unsigned);
        if (!File.Exists(signed))
            return;
        string real = Pack("soloist_release.zip", archive =>
            archive.CreateEntryFromFile(signed, "soloist.exe", CompressionLevel.Fastest)
        );
        check(
            receiver.FindDownload(downloads) == real
                && InstallAndGetError(real) == ""
                && receiver.Installed
                && receiver.FindDownload(downloads) == null,
            "the download is installed without unzipping it, and not offered twice"
        );
        TestSoloistRenewal(check, receiver, installed, real);
        Directory.Delete(Path.GetDirectoryName(installed), true);
        float progress = 0;
        Task.Run(() =>
                receiver.DownloadAndInstallAsync(new FakeDownload(File.ReadAllBytes(real)), part =>
                    progress = part
                )
            )
            .GetAwaiter()
            .GetResult();
        check(
            receiver.Installed && progress == 1 && !File.Exists(leftover),
            "Soloist is downloaded from Spotify and installed in one step"
        );
        Directory.Delete(Path.GetDirectoryName(installed), true);
        File.Delete(real);
    }

    /// <summary>A small program of Windows plays the part of the Soloist that is running.</summary>
    private static void TestSoloistRenewal(
        Action<bool, string> check,
        SoloistReceiver receiver,
        string installed,
        string package
    )
    {
        check(
            receiver.ReadExpiry() is DateTime end && end.Year >= 2026,
            "the real Soloist says when it expires"
        );
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        File.Copy(Path.Combine(system, "PING.EXE"), installed, true);
        check(receiver.ReadExpiry() == null, "a program that Spotify did not sign is not opened");
        using var playing = Process.Start(
            new ProcessStartInfo(installed, "-n 60 127.0.0.1")
            {
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            }
        );
        string folder = Path.GetDirectoryName(installed);
        try
        {
            receiver.Install(package);
            check(
                !playing.HasExited
                    && CodeSignature.IsSignedBy(installed, "Spotify AB")
                    && Directory.GetFiles(folder, "*.old").Length == 1,
                "Soloist is renewed while the earlier one keeps playing"
            );
        }
        finally
        {
            playing.Kill();
            playing.WaitForExit();
        }
        receiver.Install(package);
        check(Directory.GetFiles(folder, "*.old").Length == 0, "the next renewal cleans up");
    }

    private static void TestUpdate(Action<bool, string> check, string dir)
    {
        string app = Path.GetFullPath(Path.Combine(dir, "update", "Aura"));
        string[] files =
        [
            "Aura.exe",
            "Aura.dll",
            "Aura.deps.json",
            "Aura.runtimeconfig.json",
            "AuraEngine.dll",
        ];
        void Fill(string folder, string text)
        {
            Directory.CreateDirectory(folder);
            foreach (string name in files)
                File.WriteAllText(Path.Combine(folder, name), text);
        }
        string Read(string folder) =>
            string.Join(
                " ",
                files.Select(name => File.ReadAllText(Path.Combine(folder, name))).Distinct()
            );
        Fill(app, "old");
        Fill(app + "-update", "new");
        AppUpdate.Replace(app + "-update", app);
        check(
            Read(app) == "new" && Read(app + "-previous") == "old",
            "an update replaces the app and keeps the previous version"
        );
        Fill(app, "old");
        File.Delete(Path.Combine(app + "-update", "AuraEngine.dll"));
        bool failed = false;
        try
        {
            AppUpdate.Replace(app + "-update", app);
        }
        catch (IOException)
        {
            failed = true;
        }
        check(failed && Read(app) == "old", "a failed update leaves the version that worked");

        string built = typeof(AppUpdate).Assembly.Location;
        Fill(app + "-update", "");
        // The program of the tests has a version of its own, which is enough to compare.
        File.Copy(built, Path.Combine(app + "-update", "Aura.exe"), true);
        var version = Version.Parse(FileVersionInfo.GetVersionInfo(built).FileVersion);
        check(
            Equals(AppUpdate.FindNew(app, new(0, 0, 0, 1)), version)
                && AppUpdate.FindNew(app, version) == null
                && AppUpdate.FindNew(app + "-none", new(0, 0, 0, 1)) == null,
            "only a newer and complete version is offered"
        );
    }
}
