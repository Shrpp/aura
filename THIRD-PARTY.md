# Third-party components and services

The [MIT license](LICENSE.md) covers Aura's code. Everything below has its own terms.

## Included in Aura

| Component | Use | License |
| --- | --- | --- |
| [Schibsted Grotesk](https://github.com/schibsted/schibsted-grotesk) | Interface typeface, inside `Aura.dll` | [SIL Open Font License 1.1](src/Aura/Assets/Fonts/OFL.txt) |
| [Blood](https://github.com/anomalyco/blood) | Compiles the `AuraEngine.dll` engine | MIT. Its notices are in the folder where Blood is installed |
| .NET 10 | Runs Aura. `Aura.exe` is its standard launcher, and the setup brings the runtime unmodified | [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) and the [.NET Library License](https://dotnet.microsoft.com/dotnet_library_license.htm). Both notices are in the `dotnet` folder |
| Microsoft Visual C++ runtime | `vcruntime140.dll`, which the engine needs, in the setup | [Microsoft Software License Terms](https://visualstudio.microsoft.com/license-terms/) |

Aura uses no NuGet packages.

## Installed separately

| Program | Purpose | Required |
| --- | --- | --- |
| [Spotify Soloist](https://developer.spotify.com/personal/documentation/soloist) | Hearing the music on the PC | No, if you use another device |
| [VB-CABLE](https://vb-audio.com/Cable/) | Equalizer | No |
| [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) | Equalizer | No |

Spotify forbids redistributing Soloist. Do not include it in a copy of Aura. When the user asks for it, Aura downloads it from Spotify's own server to that PC.

## Services

| Service | What it provides | When it is used |
| --- | --- | --- |
| [Spotify](https://developer.spotify.com/terms) | Music, playlists and covers | Always |
| [LRCLIB](https://lrclib.net/docs) | Lyrics | While the lyrics view is open |
| [Spotontrack](https://www.spotontrack.com/api-documentation) | Global play counts | Only if you add your key |

Spotify is a trademark of Spotify AB. Aura is an independent project, not affiliated with Spotify or endorsed by it.
