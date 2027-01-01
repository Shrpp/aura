# Code map

Aura is a Windows Forms window that draws its whole interface with GDI+. A native engine written in Blood calculates the progress and the active lyric line.

## How the music plays

```text
Aura ── Spotify Web API ── library, searches, playlists and queue
  └──── Soloist on 127.0.0.1 ── play, pause, skip and volume on this PC
```

Aura does not handle the audio. With another device, every command goes through the Web API. On Aura PC they go straight to Soloist, which uses up no Spotify requests.

## How it is installed

```text
%LOCALAPPDATA%\Programs\Aura
  app/              The app. An update only replaces its five files
  app-update/       New version that waits to be installed
  app-previous/     Version before the last update
  dotnet/           Private .NET 10, which Aura.exe looks for in ..\dotnet
  Uninstall.exe
```

If there is no `..\dotnet`, as in `dist/Aura`, Aura uses the .NET installed on the PC.

## Folders

```text
src/
  Aura/                  App
    Program.cs           Start-up and single instance
    Dj/                  Mixer and learned taste
    Engine/              Calls to the native engine
    Infrastructure/      Paths, settings, encrypted keys, lyrics, covers and Windows controls
    Models/              Song, lyrics, catalogue item and saved session
    Services/            Player, queue, DJ, library, likes, lyrics and audio output. They never draw
    Spotify/             Web API, errors and the Soloist receiver
    Assets/Fonts/        Schibsted Grotesk and its OFL license
    UI/                  Typeface, language, icons, cover light and main window
      Canvas/            Draws texts, shapes and pictures. It knows nothing about the app
      Widgets/           Buttons, tabs and sliders, and what is under the pointer
      Motion.cs          Clock and frames of the animations
      Screens/           One class for each page and panel
      MainWindow/        The window: input, navigation, order of the layers and scrolling
  engine/aura.blood      Engine in Blood
  Setup/                 Setup and uninstaller, for the .NET Framework of Windows
tests/Aura.Tests/        Offline checks and screenshots
scripts/build.ps1        Builds and tests
scripts/publish-update.ps1  Leaves a new version ready to install from Aura
scripts/setup.ps1        Creates AuraSetup.exe with the app and .NET 10
scripts/release.ps1      Packs and signs a version. It only goes to GitHub with -Publish
scripts/precompile.ps1   Prepares the code to open sooner. Downloads Crossgen the first time
docs/                    User guide and verification reports
dist/Aura/               Compiled app (generated, outside git)
artifacts/               Intermediate files (generated, outside git)
```

## Who does what

```text
MainWindow ── keyboard, mouse, navigation, scrolling and order of the layers
  ├── Screens ── each page and panel keeps its state and draws itself
  │     └── Canvas, Widgets and Motion ── know nothing about the app
  └── Services ── hold the music and the library, and never draw
        └── Spotify Web API and Soloist
```

- A **service** keeps state and sends orders. `Player` and `Dj` tell what changed with events, and reach the rest of the app only through `IAppHost`. The tests answer in place of the window.
- A **screen** extends `AppScreen`, which gives it the canvas, the services and what every page shares.
- `Canvas` draws. `Widgets` draws what can be pressed, and remembers where it is and what the pointer or the keyboard chose. `Motion` says how far an animation is and asks for frames while something moves.
- `MainWindow.Host.cs` joins them: what the window does for the services, and what it does when they change.

The window still keeps what all pages share, such as the songs of the open page and its scroll position.

## Where everything is

The paths start with `src/Aura/` unless they start with another folder of the project. `Name*.cs` means every file of that class.

| I want to change | File |
| --- | --- |
| **Window** | |
| Start-up, clock and creation of every piece | `UI/MainWindow/MainWindow.cs` |
| What the services ask of the window, and their events | `Services/IAppHost.cs`, `UI/MainWindow/MainWindow.Host.cs` |
| Order of the layers | `UI/MainWindow/MainWindow.Painting.cs` |
| Changing page and going back | `UI/MainWindow/MainWindow.Navigation.cs` |
| Mouse and keyboard | `UI/MainWindow/MainWindow.Input.cs` |
| Scrolling and loading more rows | `UI/MainWindow/MainWindow.Scrolling.cs`, `UI/MainWindow/MainWindow.Paging.cs` |
| Opening and closing panels | `UI/MainWindow/MainWindow.Overlay.cs` |
| Page changes and moving rows | `UI/MainWindow/MainWindow.Transitions.cs` |
| Long titles | `UI/MainWindow/MainWindow.Marquee.cs` |
| Right-click menu and pasted links | `UI/MainWindow/MainWindow.ContextMenu.cs`, `UI/MainWindow/MainWindow.MenuDrawing.cs`, `UI/MainWindow/MainWindow.Links.cs` |
| Text boxes, empty pages, loading indicator and texts of the tooltips | `UI/MainWindow/MainWindow.Controls.cs` |
| Full screen and window position | `UI/MainWindow/MainWindow.FullScreen.cs`, `UI/MainWindow/MainWindow.WindowPlace.cs` |
| Icon on the taskbar, in Start and on the desktop | `Infrastructure/PinnedIcon.cs`, `Infrastructure/TaskbarIdentity.cs`, `Infrastructure/Shortcut.cs` |
| Media keys, taskbar buttons and global shortcuts | `UI/MainWindow/MainWindow.MediaKeys.cs`, `UI/MainWindow/MainWindow.Shortcuts.cs`, `Infrastructure/TaskbarButtons.cs` |
| Icon next to the clock and full exit | `UI/MainWindow/MainWindow.Tray.cs`, `Infrastructure/RunningCopy.cs` |
| Account and its picture | `UI/MainWindow/MainWindow.Account.cs`, `UI/MainWindow/MainWindow.AccountPhoto.cs` |
| Notices of the limits of Spotify, and retries | `UI/MainWindow/MainWindow.Limits.cs`, `Spotify/SpotifyClient.cs` |
| Memory while minimized | `UI/MainWindow/MainWindow.Memory.cs` |
| **Services** | |
| Synchronisation with Spotify and orders | `Services/Player.cs`, `Services/Player.Controls.cs` |
| Queue, shuffle and edits of the queue | `Services/Player.Queue.cs`, `Services/Player.Shuffle.cs`, `Services/Player.PendingQueue.cs`, `Services/Player.QueueEditing.cs`, `Services/Player.QueueUndo.cs` |
| Last session and sleep timer | `Services/Player.Session.cs`, `Services/Player.SleepTimer.cs` |
| Fade between songs | `Services/TrackFader.cs`, `Models/TrackFade.cs`, `Infrastructure/ProcessVolume.cs` |
| Songs to discover in Home | `Services/Dj.Suggestions.cs` |
| DJ and the music saved for it | `Services/Dj.cs`, `Services/Dj.Music.cs`, `Dj/` |
| Pause when the headphones leave | `Services/SmartPause.cs`, `Infrastructure/SpeakerWatcher.cs`, `Infrastructure/CoreAudio.cs` |
| Audio output | `Services/AudioOutput.cs`, `Spotify/SoloistReceiver*.cs` |
| Playlists, albums and artists of the user | `Services/Library.cs`, `Services/ItemList.cs` |
| Mark on the playlists that changed | `Services/PlaylistVersions.cs` |
| Liked Songs, also those saved on the PC | `Services/LikedSongs.cs`, `Services/LikedReader.cs`, `UI/MainWindow/MainWindow.Likes.cs` |
| Lyrics of the current song | `Services/LyricsReader.cs` |
| Order of the lyrics services, time limits and memory | `Services/LyricsFinder.cs` |
| Each lyrics service, and which edition fits a song | `Lyrics/` |
| Formats of the lyrics | `Models/Lyrics.cs`, `Models/EnhancedLrc.cs`, `Models/LyricsFile.cs`, `Models/TtmlLyrics.cs` |
| New releases of the artists | `Services/ReleaseReader.cs`, `UI/Screens/ReleasesScreen.cs` |
| Names with typing mistakes, sentences such as “rock of the 2000s” | `Search/NameMatch.cs`, `Search/SearchIntent.cs`, `aura.blood` |
| Artists that this PC knows, to correct names | `Services/KnownMusic.cs` |
| Values of each filter, and how many songs they leave | `Models/ListView.cs`, `UI/Screens/FilterPanel.cs` |
| **Screens** | |
| Home and its data. `HomeScreen.Content.cs` chooses what each section shows, and `HomeScreen.News.cs` draws the new songs | `UI/Screens/HomeScreen*.cs` |
| Search and recent searches | `UI/Screens/SearchScreen*.cs` |
| Artists | `UI/Screens/ArtistScreen.cs`, `UI/ArtistPhoto.cs` |
| Collection as covers or as a list. `Tools` has the groups and the order | `UI/Screens/CollectionScreen*.cs` |
| Playlists made by Spotify and their page | `Models/SpotifyLists.cs`, `UI/Screens/SpotifyListsScreen.cs` |
| Deleting a playlist | `UI/Screens/DeletePlaylistPanel.cs` |
| Following artists and saving albums | `UI/MainWindow/MainWindow.SavedItems.cs` |
| Playlists, albums and Liked: table, filters, order, selection and saved lists | `UI/Screens/TrackListScreen*.cs`, `Models/ListView.cs` |
| Adding to playlists and creating them | `UI/Screens/PlaylistEditor.cs` |
| Repeated songs of a playlist: finding, removing and choosing | `Search/DuplicateFinder.cs`, `Services/DuplicateRemover.cs`, `UI/Screens/DuplicatesScreen.cs` |
| Now playing and lyrics | `UI/Screens/NowPlayingScreen*.cs` |
| Queue panel and page | `UI/Screens/QueuePanel*.cs` |
| DJ panel | `UI/Screens/DjPanel.cs` |
| Credits | `UI/Screens/CreditsPanel.cs`, `Models/SongCredits.cs` |
| Quick palette | `UI/Screens/QuickPalette.cs` |
| Palette over the other apps | `UI/Screens/GlobalPalette.cs`, `Infrastructure/ShortcutKeys.cs`, `UI/MainWindow/MainWindow.Shortcuts.cs` |
| What both palettes share: finding and drawing rows | `Search/PaletteSearch.cs`, `UI/Screens/PaletteRow.cs` |
| Top bar and search box | `UI/Screens/TopBar*.cs` |
| Player and mini player | `UI/Screens/PlayerBar.cs`, `UI/Screens/MiniPlayer.cs` |
| Devices | `UI/Screens/DevicesScreen.cs` |
| Soloist: page, installation, renewal and silence | `UI/Screens/SoloistScreen*.cs`, `Infrastructure/SoundCheck.cs`, `Infrastructure/CodeSignature.cs` |
| Settings: one file per kind of section, and `Rows` with what they are made of | `UI/Screens/SettingsScreen*.cs`, `Infrastructure/SystemEqualizer.cs` |
| Guide of the first day and permissions | `UI/Screens/GuideScreen*.cs`, with its moving pictures in `GuideScreen.Pictures.cs` |
| Messages for the author | `UI/Screens/ReportScreen.cs`, `Infrastructure/ProblemReport.cs` |
| Global play counts | `UI/Screens/StreamCountsScreen.cs` |
| Notices | `UI/Screens/Notices.cs`, `UI/Toast.cs` |
| One-click update and versions over the internet | `UI/Screens/Updates.cs`, `Infrastructure/AppUpdate.cs`, `Infrastructure/UpdateFeed.cs` |
| Playlists that Spotify mixes, and their label | `Services/MixedPlaylists.cs`, `UI/Screens/MixLabel.cs` |
| The collection of the last time, to open without a connection | `Services/Library.Saved.cs` |
| Notice of no connection, or of Spotify down, in the top bar | `UI/Screens/ConnectionPill.cs`, `Infrastructure/InternetCheck.cs` |
| Covers, their light and their colour | `UI/Screens/CoverStore.cs`, `UI/Screens/Backdrop.cs`, `UI/CoverLight.cs` |
| Long lists of songs, encrypted | `Infrastructure/SavedJson.cs`, `Infrastructure/ServiceSecret.cs` |
| Memory given back when nothing moves | `UI/MainWindow/MainWindow.Memory.cs` |
| Speed while another program has the focus | `Infrastructure/ProcessSpeed.cs`, `UI/MainWindow/MainWindow.Memory.cs` |
| Moving clouds: lyrics, DJ button and Liked Songs | `UI/Clouds.cs`, `UI/Screens/Backdrop.Clouds.cs`, `UI/Screens/CloudPatch.cs`, `UI/PixelCopy.cs`, `UI/Screens/LikedCover.cs` |
| **Drawing** | |
| Texts, shapes, outlines and keys | `UI/Canvas/` |
| Radii and rounded covers | `UI/Canvas/Shapes.cs`, `UI/MainWindow/MainWindow.Shapes.cs` |
| Buttons, tabs, sliders, switches and tooltips | `UI/Widgets/` |
| Animations | `UI/Motion.cs`, `UI/MainWindow/MainWindow.Motion.cs` |
| Saved drawings | `UI/RasterCache.cs` |
| Dark and light theme | `UI/Palette.cs`, `UI/MainWindow/MainWindow.Theme.cs` |
| Logo, name, gear, DJ record, icons and flags | `UI/Artwork.cs`, `UI/IconShapes.cs`, `UI/Flags.cs` |
| Language, and one table of texts for each | `UI/Language.cs`, `UI/*Texts.cs` |
| **Outside the app** | |
| README banner | `tests/Aura.Tests/Banner.cs` |
| Installing and uninstalling | `src/Setup/Installer.cs`, `src/Setup/SetupWindow.cs`, `scripts/setup.ps1` |
| Publishing a version | `scripts/release.ps1` |
