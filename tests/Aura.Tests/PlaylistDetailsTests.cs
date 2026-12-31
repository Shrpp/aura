using System.Net;

namespace Aura;

internal sealed partial class MainWindow
{
    private static void TestPlaylistDetails(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        _ = window.Handle;
        window.PlaylistEditor.OwnUserId = "me";
        MediaItem mine = new(
            "mine",
            "Mornings",
            "old",
            OwnerId: "me",
            Description: "Coffee & sun",
            IsPublic: true
        );
        MediaItem shared = new("shared", "Trip", OwnerId: "other", IsCollaborative: true);
        window.Library.Playlists.Items.AddRange([mine, shared]);
        check(
            window.PlaylistDetails.FindOwn(new("mine", "Mornings")) == mine
                && window.PlaylistDetails.FindOwn(shared) == null
                && window.GetItemActions(mine, Page.Playlist).Any(entry => entry.Icon == Icons.Edit)
                && !window
                    .GetItemActions(shared, Page.Playlist)
                    .Any(entry => entry.Icon == Icons.Edit),
            "only the owner can edit the details of a playlist"
        );

        window.Page = Page.Playlist;
        window.CurrentItem = mine;
        window.History.Add(new(Page.Playlist, mine, 0, null));
        window.PlaylistDetails.Open(mine);
        check(
            window.PlaylistDetails.Box.Text == "Coffee & sun" && window.InputBox.Text == "Mornings",
            "the panel opens with the name and the description of Spotify"
        );

        window.InputBox.Text = "Sundays";
        window.RunAndReport(window.PlaylistDetails.SaveAsync);
        check(
            Eventually(() => server.Requests.Count == 1)
                && server.Requests[0].Path == "/v1/playlists/mine"
                && server.Requests[0].Body == """{"name":"Sundays"}""",
            "saving sends only what changed"
        );
        server.Reply("", HttpStatusCode.InternalServerError);
        check(
            Eventually(() => !window.PlaylistDetails.IsSaving)
                && window.OpenOverlay == Overlay.PlaylistDetails
                && window.InputBox.Text == "Sundays"
                && window.CurrentItem.Name == "Mornings",
            "a rejected change stays in the panel to try again"
        );

        string file = Path.Combine(DataFolder, "cover-test.png");
        using (var picture = DemoCovers.Create(1))
            picture.Save(file, ImageFormat.Png);
        window.RunAndReport(() => window.PlaylistDetails.UseCoverAsync(file));
        check(
            Eventually(() => window.CoverStore.Pictures.Keys.Any(IsLocal)),
            "the chosen picture shows before saving"
        );
        window.RunAndReport(window.PlaylistDetails.SaveAsync);
        Eventually(() => server.Requests.Count == 2);
        server.Reply("");
        Eventually(() => server.Requests.Count == 3);
        byte[] sent = Convert.FromBase64String(server.Requests[2].Body);
        check(
            server.Requests[2].Path == "/v1/playlists/mine/images"
                && sent[0] == 0xff
                && sent[1] == 0xd8,
            "the cover goes as a JPEG in Base64"
        );
        server.Reply("", HttpStatusCode.Accepted);
        check(
            Eventually(() => window.OpenOverlay == Overlay.None)
                && window.CurrentItem.Name == "Sundays"
                && window.History[0].Item.Name == "Sundays"
                && window.Library.Playlists.Items[0].Name == "Sundays"
                && IsLocal(window.Library.Playlists.Items[0].Cover),
            "the new name and cover show at once"
        );
        Eventually(() => server.Requests.Count == 4);
        server.Reply("""{"images":[{"url":"old"}]}""");
        Eventually(() => server.Requests.Count == 5);
        server.Reply("""{"images":[{"url":"new"}]}""");
        check(
            Eventually(() => window.CurrentItem.Cover == "new")
                && window.CoverStore.Pictures.ContainsKey("new")
                && !window.CoverStore.Pictures.Keys.Any(IsLocal),
            "the cover takes its address in Spotify when it is ready"
        );

        window.PlaylistDetails.Open(window.CurrentItem);
        window.ClientSize = new(1170, 758);
        using (var picture = new Bitmap(1170, 758))
        using (var graphics = Graphics.FromImage(picture))
        {
            window._overlayOpenedAt = 0;
            window.DrawWindow(graphics);
            // The cover, public, private, save, cancel and the cross of the panel.
            window.Widgets.HitAreas[2].Action();
        }
        window.PlaylistDetails.Box.Text = "";
        window.RunAndReport(window.PlaylistDetails.SaveAsync);
        check(
            Eventually(() => server.Requests.Count == 6)
                && server.Requests[5].Body == """{"description":"","public":false}""",
            "the privacy is saved with the description"
        );
        server.Reply("");
        Eventually(() => window.OpenOverlay == Overlay.None);
        check(
            window.CurrentItem is { IsPublic: false, Description: "" },
            "the playlist remembers its privacy"
        );
        window.PlaylistDetails.Open(window.CurrentItem);
        window.RunAndReport(window.PlaylistDetails.SaveAsync);
        check(
            window.OpenOverlay == Overlay.None && server.Requests.Count == 6,
            "without changes nothing is sent"
        );

        var slow = new SlowServer();
        var reading = new SpotifyClient(slow).GetPlaylistPageAsync(0);
        slow.Reply(
            """
            {"items":[
              {"id":"a","name":"A","description":"null","public":true},
              {"id":"b","name":"B","description":"Rock &amp; roll","public":null}
            ]}
            """
        );
        Eventually(() => reading.IsCompleted);
        var read = reading.Result.Items;
        check(
            read[0] is { Description: "", IsPublic: true }
                && read[1] is { Description: "Rock & roll", IsPublic: null },
            "read the description and the privacy of a playlist"
        );
        const string album = "ab67616d00001e02";
        check(
            CoverStore.GetLargeCover($"https://mosaic.scdn.co/300/{album}1{album}2")
                == "https://mosaic.scdn.co/640/ab67616d0000b2731ab67616d0000b2732",
            "the large mosaic keeps its four albums"
        );

        window.PlaylistDetails.Open(window.CurrentItem);
        window.RunAndReport(() => window.PlaylistDetails.UseCoverAsync(file));
        Eventually(() => window.CoverStore.Pictures.Keys.Any(IsLocal));
        window.CloseOverlay();
        check(
            !window.CoverStore.Pictures.Keys.Any(IsLocal) && window.CurrentItem.Cover == "new",
            "closing the panel leaves the cover as it was"
        );
        File.Delete(file);
        window.DisposeGraphics();

        const string EarlierScopes =
            "playlist-read-private playlist-read-collaborative user-library-read "
            + "user-library-modify user-read-playback-state user-modify-playback-state "
            + "user-top-read user-read-recently-played user-follow-read user-follow-modify "
            + "playlist-modify-private playlist-modify-public";
        SpotifyClient earlier = new(new SlowServer(), EarlierScopes);
        check(
            !earlier.CanChangeCovers && earlier.MissingPermissions.Length == 0,
            "a session without the permission for covers is still complete"
        );
    }

    private static bool IsLocal(string cover) => cover.StartsWith(CoverStore.LocalPrefix);

    private static void TestCoverUpload(Action<bool, string> check)
    {
        string file = Path.Combine(DataFolder, "photo-test.jpg");
        // Noise is what a JPEG shrinks worst. The left half is red to see which way it turns.
        using (var photo = new Bitmap(1600, 1200, PixelFormat.Format24bppRgb))
        {
            var data = photo.LockBits(
                new(0, 0, 1600, 1200),
                ImageLockMode.WriteOnly,
                photo.PixelFormat
            );
            byte[] noise = new byte[data.Stride * 1200];
            new Random(1).NextBytes(noise);
            for (int row = 0; row < 1200; row++)
            for (int column = 0; column < 800; column++)
            {
                int place = row * data.Stride + column * 3;
                noise[place] = noise[place + 1] = 0;
                noise[place + 2] = 255;
            }
            Marshal.Copy(noise, 0, data.Scan0, noise.Length);
            photo.UnlockBits(data);
            var turn = (PropertyItem)
                System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(
                    typeof(PropertyItem)
                );
            (turn.Id, turn.Type, turn.Len, turn.Value) = (0x112, 3, 2, [6, 0]);
            photo.SetPropertyItem(turn);
            photo.Save(file, ImageFormat.Jpeg);
        }
        var (picture, jpeg) = CoverUpload.Prepare(file);
        using (picture)
        {
            var top = picture.GetPixel(320, 40);
            check(
                picture.Width == CoverUpload.Side
                    && picture.Height == CoverUpload.Side
                    && Convert.ToBase64String(jpeg).Length <= 256 * 1024,
                "a large photo becomes a square that Spotify accepts"
            );
            check(top.R > 240 && top.G < 20, "a photo from a phone stands upright");
        }
        File.WriteAllText(file, "not a picture");
        string error = "";
        try
        {
            CoverUpload.Prepare(file);
        }
        catch (InvalidOperationException ex)
        {
            error = ex.Message;
        }
        File.Delete(file);
        check(
            error == Translate("Aura can't use that picture."),
            "a file that is not a picture says so"
        );
    }
}
