# Installing Aura

You only need to do this once.

## Before you start

- 64-bit Windows 10 or 11.
- A Spotify **Premium** account.
- [.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0) for Windows x64. Choose **Desktop Runtime**, not the SDK.

## 1. Copy Aura

1. Unzip Aura into a folder of your own, for example `%LOCALAPPDATA%\Programs\Aura`. Avoid `Program Files`, where Aura could not update itself.
2. Keep all the files together and open **Aura.exe**.
3. Windows may warn that it does not know the app, because it has no paid certificate. Continue only if its author gave it to you.

## 2. Connect your account

Each person creates their own **Client ID**. It is free. Do not use someone else's: you would also share Spotify's request limit.

1. When Aura opens you see **Connect your Spotify**, with the permissions it asks for and what they are for. Press **Copy address** and then **Open dashboard**.
2. In the [Spotify dashboard](https://developer.spotify.com/dashboard), choose **Create app**. Give it any name you like. If it asks for the type of integration, choose **Web API**.
3. In **Redirect URIs** add exactly `http://127.0.0.1:43821/callback`, with no trailing slash. Read Spotify's terms and save.
4. Copy the **Client ID** and paste it into Aura. Do not use the **Client Secret**.
5. Press **Continue with Spotify**, authorise it in the browser and return to Aura.

During sign-in, Aura listens only on your PC for up to four minutes. If you see an address error, check port 43821 and the `/callback` path.

If you come from an earlier version, Aura shows **Spotify permissions** once. With **Not now** everything else keeps working, and you can grant them later in **Settings → Account → Permissions**.

## 3. Hear the music on this PC

This step installs **Soloist**, Spotify's official receiver. Without it, Aura can control the music of another device.

1. Download the **x86_64 Windows** version from the [official Soloist page](https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates).
2. Unzip it into `%LOCALAPPDATA%\Programs\AuraSoloist`, so that `soloist.exe` is directly inside. Open Aura again.
3. In **Settings → Playback → Audio on this PC**, press **Get a key**. Create the key in the [Soloist dashboard](https://developer.spotify.com/dashboard/soloist) with the same Premium account.
4. Paste it into Aura's hidden field and press **Save and start**. It is not the Client ID. Do not share it.
5. With your phone on the same network, open Spotify, go to the device picker and choose **Aura PC**. Spotify for desktop also works.
6. When **Linked and chosen as the output** appears, you can close Spotify and choose a song in Aura.

You only need the phone the first time, or if you change the key or the account.

### Renewing Soloist

Spotify makes each version of Soloist **expire 90 days after it was built**. Aura will tell you when that happens. Download the new one from the same page and replace the files in `%LOCALAPPDATA%\Programs\AuraSoloist` with Aura closed. The key and the link are kept.

## If something goes wrong

| Problem | What to do |
| --- | --- |
| Aura does not open | Install .NET **Desktop** Runtime 10 x64. |
| Aura PC does not appear on the phone | Check that both use the same network and account, and that Windows allows access on your private network. |
| Soloist closes | It may have expired, or the key is not valid. Renew it or use **Change key**. |
| “Spotify has limited…” | Wait until the time shown in the notice. Everything else keeps working. |

To change accounts on a shared PC, sign out of Aura, close it and delete the `%LOCALAPPDATA%\AuraMusic\Soloist` folder.

Read the [terms of use](../TERMS.md) and the [privacy policy](../PRIVACY.md) too.
