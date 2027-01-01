<p align="center"><img src="docs/images/banner.png" alt="Aura" width="800"></p>

<p align="center">A minimal, lightweight Spotify Premium client for Windows, with a native engine written in <a href="https://github.com/anomalyco/blood">Blood</a>.</p>

![Aura's Home page](docs/images/home.png)

Aura controls your Spotify from a simple window that takes its colour from each cover. It plays on your PC or on any of your devices. The compiled app takes about 2.5 MB and speaks English, Spanish, Portuguese, French, German and Italian.

## Download

**[Download AuraSetup.exe](https://github.com/Shrpp/aura/releases/latest/download/AuraSetup.exe)**, open it and press **Install**. It needs no administrator rights, and Aura tells you when there is a new version.

Windows may warn that it does not know the app, because it has no paid certificate. The [installation guide](docs/install.md) explains that step and how to connect your Spotify.

## What it does

- **Its own DJ.** It mixes your music with discoveries, and learns from what you skip and what you hear to the end.
- **Synchronised lyrics.** Click a line to jump to that moment. The mini player shows the line that is sung.
- **Playlists your way.** Filter by artist, album, era, date or duration, sort by column, edit your playlists and find repeated songs.
- **A clear queue.** Move, remove or shuffle songs without cutting the one that is playing.
- **Sound.** Fade between songs and an optional equalizer.
- **Quick palette.** Ctrl K jumps to a song, a playlist or a setting as you type. It can also open over any other app.
- **Full screen.** A large cover and lyrics for a television or a second monitor.
- **Comfort.** Pause when the headphones disconnect, media keys, mini player, sleep timer and keyboard shortcuts.

| Playlists | Lyrics |
| --- | --- |
| ![Playlist with album and date](docs/images/playlist.png) | ![Synchronised lyrics](docs/images/lyrics.png) |

The screenshots use invented music.

## Built to be light

Aura has no embedded browser. The window is C# with Windows Forms, and a small native engine written in **[Blood](https://github.com/anomalyco/blood)** handles the calculations that repeat while the music plays:

- **Playback position**, estimated between readings from the player.
- **Active lyric line**, found with a binary search.
- **Lyric timestamps**, read when a song loads.

The engine compiles to `AuraEngine.dll`, which takes 66 KB. Its commented source is in [`src/engine/aura.blood`](src/engine/aura.blood).

Other optimisations are on the C# side. Texts and covers are drawn once and reused, animations stop when nothing moves, and Aura returns memory to Windows when you minimise it.

## Requirements

- 64-bit Windows 10 or 11
- Spotify Premium
- Your own Spotify Client ID, which is free
- [Soloist](https://developer.spotify.com/personal/documentation/soloist), if you want to hear the music on that PC

The setup brings .NET 10, so there is nothing else to install for Aura to open. With it, Aura takes about 180 MB on the disk.

## Documentation

| Using Aura | Working on the code |
| --- | --- |
| [Install](docs/install.md) | [Contribute, build and test](CONTRIBUTING.md) |
| [User guide](docs/user-guide.md) | [Code map](docs/architecture.md) |
| [Privacy](PRIVACY.md) | [Rules for agents](AGENTS.md) |
| [Terms of use](TERMS.md) | [Test reports](docs/verification/history) |
| [Security](SECURITY.md) | |

## Known limits

- Spotify does not let other apps download music, overlap songs or use its DJ with a voice.
- Playlists made by Spotify, such as Top 50, show their songs after you play them once.
- Spotify can limit requests for a while. Aura says so and tries again.

## License

The code is under the [MIT license](LICENSE.md). The typeface and the services have [their own terms](THIRD-PARTY.md).

Aura is an independent project. It is not affiliated with Spotify AB or endorsed by it. Spotify is a trademark of Spotify AB.
