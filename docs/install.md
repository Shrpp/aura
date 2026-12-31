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

Aura looks for new versions and downloads them by itself. When one is ready, **Update** appears in the top bar.

To remove it, open **Installed apps** in the Windows settings and choose **Aura → Uninstall**. You decide whether your session and settings are deleted too.

## 2. Follow the guide

The first time, Aura explains what it asks Spotify for and then guides you through four steps. A small picture beside each one shows what you will see. Aura marks each step when it is done. You can stop with **Not now** and finish later in **Settings → Playback → Audio on this PC**.

### Your Spotify

Each person creates their own **Client ID**. It is free. Do not use someone else's: you would also share Spotify's request limit.

1. Press **Open dashboard** and choose **Create app**. Any name and description will do.
2. Press **Copy address** and paste it in **Redirect URIs**. It must be exactly `http://127.0.0.1:43821/callback`, with no trailing slash. Press **Add**.
3. Tick **Web API**, read Spotify's terms and save.
4. Copy the **Client ID** and return to Aura, which fills it in. You can also paste it yourself. Do not use the **Client Secret**.
5. Press **Continue with Spotify**, authorise it in the browser and return to Aura.

During sign-in, Aura listens only on your PC for up to four minutes. If you see an address error, check port 43821 and the `/callback` path.

### The player

**Soloist** is Spotify's official receiver, and it plays the music on this PC. Without it, Aura can control the music of another device.

Press **Install Soloist**. Aura downloads it from Spotify, checks that Spotify signed it and installs it. If the download fails, press **Open the page** and choose **x86_64 Windows** on [Spotify's page](https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates). Return to Aura without unzipping the file: it finds it in your Downloads folder. If you saved it somewhere else, press **Choose the file**.

### Your key

Press **Get a key** and create it in the [Soloist dashboard](https://developer.spotify.com/dashboard/soloist) with the same Premium account. Paste it into Aura and press **Save and start**. It is not the Client ID. Do not share it.

### Connect it to Spotify

Tell Spotify once that this player is yours. Choose how in the guide:

- **With this PC.** Open the Spotify app for Windows, play any song, press the device icon at the bottom right and choose **Aura PC**.
- **With your phone.** On the same network as the PC, open Spotify, play any song, tap the device icon and choose **Aura PC**.

When Aura says that it is ready, you can close Spotify and choose a song. You only do this again if you change the key or the account.

### Renewing Soloist

Spotify makes each version of Soloist **expire 90 days after it was built**. From ten days before, Aura shows a notice once a day. Press **Renew** there or in **Audio on this PC**. If music is playing it goes on, and the new version starts the next time Soloist does. If it has already expired, press **Install Soloist** in the same page. The key and the link are kept.

## If something goes wrong

| Problem | What to do |
| --- | --- |
| Aura does not open | Open `AuraSetup.exe` again and press **Install**. Your session and settings are kept. |
| Aura PC does not appear in Spotify | Check that Spotify uses the same account and, with a phone, the same network. Windows must allow access on your private network. |
| Soloist closes | It may have expired, or the key is not valid. Renew it or use **Change key**. |
| “Spotify has limited…” | Wait until the time shown in the notice. Everything else keeps working. |

To change accounts on a shared PC, sign out of Aura, close it and delete the `%LOCALAPPDATA%\AuraMusic\Soloist` folder.

Read the [terms of use](../TERMS.md) and the [privacy policy](../PRIVACY.md) too.
