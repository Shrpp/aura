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
    Spotify/             Web API, errors and the Soloist receiver
    Assets/Fonts/        Schibsted Grotesk and its OFL license
    UI/                  Typeface, language, icons, cover light and main window
      Canvas/            Draws texts, shapes and pictures. It knows nothing about the app
      Widgets/           Buttons, tabs and sliders, and what is under the pointer
      Motion.cs          Clock and frames of the animations
      MainWindow/        One piece per feature (Search, Queue, Playback…)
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

`MainWindow` still holds the pages and the state of the music. It draws through three classes that know nothing about it:

- `_canvas` draws. It has no buttons and no state of the app.
- `_widgets` draws what can be pressed, and remembers where it is and what the pointer or the keyboard chose.
- `_motion` says how far an animation is and asks for frames while something moves.

The next pieces that will leave `MainWindow` are the services that hold state and never draw, such as the lyrics, and then the pages.

## Where everything is

Unless the full path is given, the files in this table start with `src/Aura/UI/MainWindow/MainWindow.`

| I want to change | File |
| --- | --- |
| General state and clock | `cs` |
| Notices | `Toast.cs` |
| Colours and cover light | `Theme.cs` |
| Changing page and going back | `Navigation.cs` |
| Right-click menu and pasted links | `ContextMenu.cs`, `MenuDrawing.cs`, `Links.cs` |
| Sleep timer and window position | `SleepTimer.cs`, `WindowPlace.cs` |
| Top bar, player and mini player | `Chrome.cs` |
| Logo, name, gear, DJ record and icons | `src/Aura/UI/Artwork.cs`, `src/Aura/UI/IconShapes.cs` |
| README banner | `tests/Aura.Tests/Banner.cs` |
| Magnifier that becomes the search box | `SearchBar.cs` |
| Text drawing | `src/Aura/UI/Canvas/Canvas.Labels.cs`, `src/Aura/UI/Canvas/Canvas.Outlines.cs` |
| Language, and one table of texts for each | `src/Aura/UI/Language.cs`, `src/Aura/UI/*Texts.cs` |
| Problem reports | `Report.cs`, `src/Aura/Infrastructure/ProblemReport.cs` |
| Quick palette, drawn keys and their settings page | `Palette.cs`, `src/Aura/UI/Canvas/Canvas.Keys.cs`, `KeyboardSettings.cs` |
| Mini player | `MiniPlayer.cs` |
| Full screen | `FullScreen.cs`, `NowPlaying.cs` |
| Renewal of Soloist | `SoloistRenewal.cs`, `src/Aura/Spotify/SoloistReceiver.Install.cs` |
| Buttons in the taskbar preview | `src/Aura/Infrastructure/TaskbarButtons.cs`, `MediaKeys.cs` |
| Dark and light theme | `src/Aura/UI/Palette.cs`, `Theme.cs`, `src/Aura/UI/CoverLight.cs` |
| Picture of the account | `AccountPhoto.cs` |
| Spotify limits and retries | `Limits.cs`, `src/Aura/Spotify/SpotifyClient.cs` |
| Saved drawings and memory | `src/Aura/UI/RasterCache.cs`, `Memory.cs` |
| Music saved for the DJ | `SavedMusic.cs` |
| Equalizer | `Equalizer.cs`, `src/Aura/Infrastructure/SystemEqualizer.cs` |
| Buttons, tabs, sliders and tooltips | `src/Aura/UI/Widgets/` |
| Text boxes, empty pages, loading indicator and texts of the tooltips | `Controls.cs` |
| Basic drawing | `src/Aura/UI/Canvas/` |
| Order of the layers | `Painting.cs` |
| Scrolling | `Scrolling.cs` |
| Mouse and keyboard | `Input.cs` |
| Media keys and global shortcuts | `MediaKeys.cs`, `Shortcuts.cs` |
| Animations and long titles | `src/Aura/UI/Motion.cs`, `Motion.cs`, `Marquee.cs` |
| Page changes and moving rows | `Transitions.cs` |
| Silence on Aura PC | `SoundCheck.cs`, `src/Aura/Infrastructure/SoundCheck.cs`, `src/Aura/Infrastructure/ProcessVolume.cs` |
| Fade between songs | `Fade.cs`, `src/Aura/Models/TrackFade.cs`, `src/Aura/Infrastructure/ProcessVolume.cs` |
| Credits | `Credits.cs`, `src/Aura/Models/SongCredits.cs` |
| Radii, surfaces and rounded covers | `src/Aura/UI/Canvas/Shapes.cs`, `src/Aura/UI/Canvas/Canvas.Shapes.cs`, `Shapes.cs` |
| Home and its data | `Home.cs`, `HomeFeed.cs`, `SpotifyLists.cs`, `SavedCharts.cs` |
| Collection as covers or names | `Collection.cs`, `CollectionGrid.cs` |
| Playlists and song table | `TrackListPage.cs`, `TrackTable.cs`, `ListCache.cs` |
| Filters, order and genres of a list | `ListTools.cs`, `Genres.cs`, `src/Aura/Models/ListView.cs` |
| Liked Songs saved on the PC | `SavedLibrary.cs` |
| Adding to playlists, creating and ordering them | `PlaylistEditing.cs`, `PlaylistOrder.cs` |
| Selecting several songs | `Selection.cs` |
| One-click update | `Update.cs`, `src/Aura/Infrastructure/AppUpdate.cs` |
| Versions over the internet | `src/Aura/Infrastructure/UpdateFeed.cs`, `scripts/release.ps1` |
| Installing and uninstalling | `src/Setup/Installer.cs`, `src/Setup/SetupWindow.cs`, `scripts/setup.ps1` |
| Following artists and saving albums | `SavedItems.cs` |
| Icon next to the clock and full exit | `Tray.cs`, `src/Aura/Infrastructure/RunningCopy.cs` |
| Guide of the first day | `Guide.cs`, `SoloistSetup.cs` |
| Settings and permissions window | `Settings.cs`, `Welcome.cs` |
| Search, artists and continuous scrolling | `Search.cs`, `RecentSearches.cs`, `Artist.cs`, `src/Aura/UI/ArtistPhoto.cs`, `Paging.cs` |
| Lyrics and the Now playing view | `Lyrics.cs`, `NowPlaying.cs` |
| Synchronisation with Spotify and controls | `Playback.cs`, `PlaybackControls.cs` |
| Queue, shuffle, DJ and its panel | `Queue.cs`, `PendingQueue.cs`, `QueueEditing.cs`, `Dj.cs`, `DjPanel.cs`, `Overlay.cs` |
| Liked Songs and covers | `Likes.cs`, `Covers.cs` |
| Audio output and Soloist | `Output.cs`, `LocalAudio.cs`, `SoloistSetup.cs`, `src/Aura/Spotify/SoloistReceiver.Install.cs`, `src/Aura/Spotify/SoloistReceiver.Control.cs`, `src/Aura/Infrastructure/CodeSignature.cs` |
| Account and last session | `Account.cs`, `Session.cs` |
| Global play counts | `StreamCounts.cs` |
