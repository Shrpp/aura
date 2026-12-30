# Installing Aura

You only need to do this once.

## Before you start

- 64-bit Windows 10 or 11.
- A Spotify **Premium** account.

## 1. Install Aura

1. Download [AuraSetup.exe](https://github.com/Shrpp/aura/releases/latest/download/AuraSetup.exe) and open it.
2. Windows may show **Windows protected your PC**, because Aura has no paid certificate. If you downloaded it from the link above, choose **More info** and then **Run anyway**.
3. Press **Install** and then **Open Aura**.

The setup includes .NET 10 and needs no administrator rights. Everything goes in `%LOCALAPPDATA%\Programs\Aura`, with a shortcut on the desktop and another in the Start menu.

Aura checks for new versions by itself. When there is one, **Update** appears in the top bar.

To remove it, open **Installed apps** in the Windows settings and choose **Aura → Uninstall**. You decide whether your session and settings are deleted too.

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

1. In Aura, open **Settings → Playback → Audio on this PC** and press **Install Soloist**. Aura downloads it from Spotify, checks that Spotify signed it and installs it.
2. If the download fails, press **Open the page** and choose **x86_64 Windows** on [Spotify's page](https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates). Return to Aura without unzipping the file: it finds it in your Downloads folder. If you saved it somewhere else, press **Choose the file**.
3. Press **Get a key**. Create the key in the [Soloist dashboard](https://developer.spotify.com/dashboard/soloist) with the same Premium account.
4. Paste it into Aura's hidden field and press **Save and start**. It is not the Client ID. Do not share it.
5. With your phone on the same network, open Spotify, go to the device picker and choose **Aura PC**. Spotify for desktop also works.
6. When **Linked and chosen as the output** appears, you can close Spotify and choose a song in Aura.

You only need the phone the first time, or if you change the key or the account.

### Renewing Soloist

Spotify makes each version of Soloist **expire 90 days after it was built**. Aura will tell you when that happens. Open **Audio on this PC** and press **Install Soloist** again. The key and the link are kept.

## If something goes wrong

| Problem | What to do |
| --- | --- |
| Aura does not open | Open `AuraSetup.exe` again and press **Install**. Your session and settings are kept. |
| Aura PC does not appear on the phone | Check that both use the same network and account, and that Windows allows access on your private network. |
| Soloist closes | It may have expired, or the key is not valid. Renew it or use **Change key**. |
| “Spotify has limited…” | Wait until the time shown in the notice. Everything else keeps working. |

To change accounts on a shared PC, sign out of Aura, close it and delete the `%LOCALAPPDATA%\AuraMusic\Soloist` folder.

Read the [terms of use](../TERMS.md) and the [privacy policy](../PRIVACY.md) too.
