# Privacy

Aura runs on your PC. It has no server of its own, no ads and no usage statistics, and its author receives none of your data.

## What it stores on your PC

Everything is in `%LOCALAPPDATA%\AuraMusic`.

| Data | Purpose | Encrypted | Deleted when you sign out |
| --- | --- | --- | --- |
| Spotify session | Not asking you to sign in every time | Yes | Yes |
| Last song, position and queue | Continuing where you left off | Yes | Yes |
| Taste learned by the DJ, with what you played lately and numbers that identify the songs you know | Choosing the mix and telling new songs from known ones | Yes | Yes |
| Your playlists, saved albums and artists that you follow, with the identifier of your account | Showing your collection at once and without a connection | Yes | Yes |
| Liked Songs, new releases and their songs, suggested songs, what Home showed last and Spotify playlists you opened | Opening sooner and asking Spotify less | Yes | Yes |
| Recent searches and what you opened from them | Showing them in Search | Yes | Yes |
| Which of your playlists Spotify mixes | Showing **Mix** on them and leaving out the fade of Aura | Yes | Yes |
| Which version of each playlist you saw last | Marking the ones that changed | Yes | Yes |
| Covers and the picture of your account, up to 24 MB and seven days | Avoiding flicker | No | No. Clear them in **Settings → On this PC** |
| Preferences and last volume of Aura PC | Remembering your settings | No | No |
| Spotontrack key, if you add one | Looking up play counts | Yes | No. Delete it in **Settings → Keys and services** |
| Soloist data | Keeping Aura PC linked | Managed by Soloist | No. Delete the `Soloist` folder |

Encryption uses DPAPI, the Windows protection tied to your user. It does not protect against a program running under your own account.

## What it sends, and to whom

- **Spotify.** Your searches, playback commands and the changes you make to your library. If you change the cover of a playlist, Aura sends the square of the picture that you see in the panel, without the place or the date that a photo can carry. If you press **Install Soloist** or **Renew**, Aura downloads that program from Spotify's server. Spotify applies [its privacy policy](https://www.spotify.com/legal/privacy-policy/).
- **LRCLIB.** Title, artist, album and length of the song, only while the lyrics view or the mini player is open. The lyrics of the last 20 songs stay in memory until you close Aura, and are never written to disk. You can turn off the lyrics of the mini player in **Settings → Lyrics**.
- **GitHub.** Aura asks for the number of the latest version when it opens, every 15 minutes and when you come back to its window after five minutes or more, and downloads it if it is newer than yours. It installs it only if you press **Update**. It sends no data about you or your music. GitHub applies [its privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).
- **The author of Aura.** Nothing by itself. The form in **Settings → Contact** opens an email in your own app, with what you wrote. If you report a problem, it adds the details that the page shows. It arrives only if you send it, from your address.
- **Spotontrack.** The ISRC code of the songs, only if you add your key.

As with any connection, these services see your IP address.

## The clipboard

In the first step of the guide, when you return to Aura, it looks at the text you copied. If it is exactly a Client ID (32 letters and digits), Aura writes it in its box. Anything else is ignored, and nothing is stored or sent. It does not look at the clipboard anywhere else.

## Permissions

Aura's first window explains each Spotify permission before asking for it. Aura never sees your password: you type it on Spotify's page.

## How to delete everything

If you installed Aura with its setup, uninstall it from Windows and choose **Also delete my session and my settings**. Then do step 3. Otherwise:

1. In Aura, choose **Settings → Account → Sign out**.
2. Close Aura completely and delete `%LOCALAPPDATA%\AuraMusic`.
3. In [the apps of your Spotify account](https://www.spotify.com/account/apps/), remove access for your app.
