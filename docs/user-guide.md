# User guide

If this is your first time, start by [installing Aura](install.md).

- [Getting started](#getting-started)
- [Your music](#your-music)
- [Listening](#listening)
- [Songs and artists](#songs-and-artists)
- [The app](#the-app)
- [Limits and requests](#limits-and-requests)
- [Shortcuts](#shortcuts)

## Getting started

### Continue where you left off

**When you open Aura again**, Home shows the last song, its position and up to 79 of the songs that followed in the available queue. Press **Resume** in Home, the central button or Space to continue if Spotify has nothing playing. You can move the position before resuming. If Spotify is already playing another song on the selected output, Aura follows that song.

The app keeps this data in `%LOCALAPPDATA%\AuraMusic\resume.dat`, protected with DPAPI for your Windows user. It is updated when the song changes, the queue arrives, you move the position, you pause, you close the window, and about every 15 seconds of playback. Signing out in Settings deletes the saved point. To play you need a connection and an available output. The recovered queue depends on the songs Spotify returned. The audio plays through Spotify Connect.

### Home

**Home** opens with a DJ mix for that time of day. Choose the level and press **Play**. Right below are up to six new songs of your artists, from the last 60 days. Then come your playlists, what you heard recently and six songs to discover. Nothing appears in two sections, and what you are looking at does not change until you rest the pointer or come back.

**New from your artists** shows what it knew last time as soon as Aura opens, and looks for more once a day. Press a song to play it, and the rest of the row follows.

**Songs to discover** come from artists close to yours. Aura looks for them once a day and shows others each time it opens. Press one to play it, and the rest of the row follows.

You will also find Spotify's playlists. **See all**, next to **Trending**, opens a page with more than 80 of them, by kind. Spotify does not let other apps search for its own playlists, so the list comes with Aura.

- **Trending** gathers Top 50 Global, the weekly top, Today’s Top Hits, Viral Hits, New Music Friday and Fresh Finds.
- **Top 50 by country** covers 18 countries and is updated daily. Spotify publishes 50 songs per list, not 100.

Open a playlist and press **Play**, or use the button that appears over the cover. Spotify does not give its songs to other apps in advance, so Aura shows them when the playlist starts. It then keeps them encrypted on your PC: next time they appear as you enter, with the date they were read. They are updated when you press **Play** again with the Aura PC output. Until then you may see an earlier version. Signing out deletes them. Personal playlists, such as “Discover Weekly”, cannot be offered here.

### Search

**Search** opens from the search box in the top bar. Click it and type. The keys drawn on it, Ctrl + K, open the [quick palette](#quick-palette) instead. It gathers songs, artists, albums and playlists in a single request. Results update as you type, paste or delete. Aura waits 180 ms after the last key to group quick changes. Press Enter to search immediately. With an empty box you see the last 20 songs, artists, albums and playlists that you opened from Search, with their covers. Press a song to play it at once, or an artist, an album or a playlist to open its page. If you pressed Enter and opened nothing, the text stays there to search it again. They are kept encrypted on this PC, and you can delete one or all. Use the filters to expand a category. Each one scrolls continuously on its own. When you open an artist or a playlist and come back, the filter and the position are restored. If Spotify does not allow reading a playlist, Aura offers to open it in Spotify.

**Typing mistakes.** If you write *the weknd* or *bad buny*, Aura corrects the name when it belongs to an artist of your music, and says so above the results. Press **Search “…” instead** to look for exactly what you typed. The artists come from your Liked Songs, the DJ and the ones you follow, so Aura asks Spotify nothing more. The quick palette forgives mistakes too, after the names that match exactly.

**Your own words.** You can describe the music: *rock of the 2000s*, *reggaeton of the 2010s*, *calm songs* or *my songs by Bad Bunny*. Aura understands genres, decades, some moods, artists and “my”, in its six languages, and combines them. It uses fixed rules, not artificial intelligence. Genres and years become Spotify's own filters. Spotify has no filter for moods, so those also search for playlists. Spotify does not say the genre of your songs, so a request with a genre always searches all of Spotify. With “my” and no genre, Aura looks only in your Liked Songs, on this PC, and you must have opened that page once.

### The audio output

**The audio output** appears in the top bar, to the left of the **Settings** gear, with the picture of your Spotify account. If you have none, it shows the first letter of your name. The dot tells the state of the output. Green means the receiver is available. If it is already active, choosing it again avoids a second transfer. If Spotify restricts control, open Devices in Spotify and choose Aura PC again.

**If the song advances and nothing is heard** on Aura PC, Aura looks for the cause in Windows and tells you: there is no output connected, Soloist is muted in the volume mixer or the sound of Windows isn't working. The first two have a button to solve them. If the sound of Windows fails, other programs fail too, and restarting the PC usually recovers it.

### Progress and volume

Drag the progress to see a preview. Aura jumps to that point when you release. On Aura PC the volume changes while you drag it. On other devices it changes when you release, to save Spotify requests. Aura remembers the last volume of Aura PC and starts with it. Hover over the icons to see their names. Pages fade as they change, covers appear gradually and the Now playing cover shrinks a little when paused. When you drag a song, its row follows the pointer and the others make room. Transitions stop when idle and respect the Windows animation effects.

## Your music

### Collection

**Collection** gathers playlists, saved albums, artists you follow and their **Releases** of the last 60 days, by date. It is shown as covers. The icon on the right switches to a list, and Aura remembers your choice. In **Playlists**, the buttons below show only the ones you created, the ones you saved or those of Spotify, and the text on the right changes the order.

**Deleting a playlist.** Hover over a cover and press the three dots, or use the right button, then **Delete playlist**. It is also in **Edit details**. Aura only offers it for playlists that you created, asks first, and the notice lets you undo it.

**Releases** also opens with **See all**, next to **New from your artists** in Home. Spotify needs one request for each artist and can block an app that asks too much, so Aura looks at a few artists each day: 6 from Home and 12 more when you open this page. Until it has seen them all, the page says how many are left.

### Playlists that changed

A green dot next to a playlist means that it changed since you last opened it. It goes away when you open it. What you change in Aura does not count. Aura looks at this when it opens and when you enter **Collection**.

### Playlists and Liked Songs

The **Artist**, **Album**, **Era**, **Added** and **Duration** buttons filter the list and can be combined. Each one shows its values with the number of songs, and you can choose several. Write to find an artist or an album. Press the cross of a button to remove its filter. Press **Title**, **Artist**, **Album**, **Added** or **Duration** to sort. A second press reverses the order and a third restores the original. **Play** and **Shuffle** use what you see. The magnifier searches by title, artist or album, ignoring accents. With a filter, an order or the magnifier, Aura first loads the whole list. Long lists take a few seconds. The target, or **Ctrl + J**, goes to the song that is playing. Press **+** to send a song to the queue.

### The heart

**Liked Songs** is controlled with the heart in the bottom bar or on each song in the lists. If the earlier session could only read the library, the first click opens Spotify to grant [the write permission](https://developer.spotify.com/personal/documentation/web-api/reference/save-library-items). Return to Aura and press the heart again to confirm. A filled heart means the song is already saved. The notice that appears lets you undo the change.

The heart is checked with Spotify when a search loads and when the song changes. If the current song is not saved, Aura looks for other editions of the recording with the same ISRC. If it finds a match, the heart reflects the saved edition. Removing it takes that edition out of your Liked Songs.

### Liked Songs on this PC

The first time you open **Liked Songs**, Aura reads the whole list in the background, a little under 50 songs per second. You can go to other pages meanwhile, and if you close Aura it continues the next time. The list stays encrypted on this PC. After that it opens at once and only asks for what is new. If you remove songs on the phone, Aura reads it again when you open the page.

The DJ and **Shuffle** need that list to choose from all your Liked Songs. Until it is complete, they use a part of it.

### The heart and other editions

If Liked Songs was saved on this PC less than seven days ago, Aura looks there for other editions of the song, without asking Spotify. An edition saved from the phone appears after you open **Liked Songs**.

### Changing your playlists

Right-click a song: **Add to a playlist…** shows your own and collaborative playlists. **New playlist…** creates a private one with that song. There is also a button in Collection. In a playlist of yours you can choose **Remove from this playlist** and undo it from the notice. Spotify removes every copy of the song, and **Undo** returns the ones Aura had loaded. If the song or another release of the same recording is already there, Aura tells you and lets you add it anyway. It checks the playlists you opened and those of up to 50 songs.

### Songs that a playlist has twice

Right-click a playlist of yours and choose **Find repeated songs**. Aura reads it whole and shows the copies in groups. **The same song** is there more than once. **The same recording on different releases** is, for example, a single that is also on the album. Remixes, live, acoustic and remastered versions do not count as copies.

Aura marks the later copies of the same song. The releases are up to you. Press a copy to choose whether it stays; one always does. Then press **Remove copies** twice. You can undo it from the notice for 12 seconds.

Spotify can only remove every copy of a song at once, so Aura adds again the ones that stay, in their places. Those get a new date in **Added**. If the connection fails halfway, the page tells you which songs are missing and **Try again** returns them. Do not close Aura before that.

### The cover, the name, the description and the privacy

In a playlist of yours, press its cover or the pencil, or right-click it and choose **Edit details**. Press the cover in the panel to choose a picture from your PC. Aura takes the square in the middle and reduces it to what Spotify accepts. **Public** playlists show on your Spotify profile and **Private** ones do not. Nothing changes until you press **Save**, which lights up when there is something to save. The description also shows under the name of the playlist. The first time you change a cover, Aura opens Spotify in your browser to ask for that permission. Then come back and choose the picture. Playlists of other people do not offer this, even if you can add songs to them.

### Saving playlists of other people

Open a playlist of another person or of Spotify and press the heart next to **Play**, or right-click it and choose **Save to your collection**. It appears in **Collection** and in Spotify. Press it again to remove it, and **Undo** brings it back. Your own playlists have the pencil instead: for Spotify, to stop following one of yours is to delete it, so Aura does not offer it.

### Ordering a playlist of yours

Hover over a row and drag the three lines that appear instead of the number. Right-click offers **Move up** and **Move down**. The change is saved in Spotify. It only works without filters or another order. If the playlist changed elsewhere, Aura moves nothing and tells you.

### Several songs at once

Press with **Ctrl** to choose one or with **Shift** to choose up to that point. **Select** in the right-click menu also works. With an open selection, a normal click adds or removes. At the top you see **Add to a playlist…**, **Add to queue** (up to 40) and **Remove**. **Esc** closes it.

### Continuous scrolling

Keep going down with the wheel, the arrows or Page Down in Liked Songs, the playlist index, the contents of each playlist, song searches, albums and each artist's discography. Aura asks for more results as you approach the end. A dot crosses a thin line while loading. If Windows animations are off, the indicator stays still. It depends on the results available in Spotify. If there is a temporary error, scroll down again to retry.

## Listening

### Aura DJ

Press the button with the colours of the cover, in the bottom bar. In **Settings → Appearance** you can give it the photo of the cover instead. Choose on the line how much you want to discover. The panel shows the song it will start with, and the circular arrow changes it. Press **Start**, or **Play** in Home. In every five songs, **My music** plays five of yours, **Balanced** three of yours and two new, and **Discover** one of yours and four new. New means that you have not saved it and that Aura does not know that you heard it. For that it uses Liked Songs, your playlists, your most played songs, what you played lately on any device and what sounded in Aura. Spotify does not share your whole history, so an old song that you never saved can still appear. **Liked Songs only** keeps to your favourites. Right-click a song or an artist and choose **DJ mix from this song** or **DJ mix from this artist** to decide how it starts: the mix opens there and leans towards related artists. If that song is already playing, it goes on without starting again. **Save this mix**, at the bottom of the panel, makes a playlist with it. The DJ learns: skipping a song before 30 seconds pushes it away, and hearing it whole or liking it brings it closer. After an early skip it rebuilds what comes next. When few songs are left it adds more. The first time, press **Allow** so that it takes your most played songs into account. Spotify's recommendations need the **Aura PC** output and **Autoplay** turned on. What it learns is kept encrypted in `%LOCALAPPDATA%\AuraMusic\taste.dat` and is deleted when you sign out. The DJ with a voice starts in Spotify's official app. The Aura PC output can receive its music through Connect, although the voice and requests depend on what the device supports.

### Recommendations

When you choose a song in Search or on an artist's page, Spotify continues with related songs that match your taste. They appear in the queue under **Recommended for you**. You can turn this off in **Settings → Playback**. You need the **Aura PC** output and **Autoplay** turned on in Spotify's settings. On other devices the rest of the list follows. If you jump to a recommendation from the queue, the ones already in it play and no more are added.

### Shuffle

**Shuffle** creates a new queue of up to 40 songs on every press. It chooses from the whole playlist or Liked Songs you have open, or from the list that plays, also the songs you have not scrolled to. In a list of more than 250 songs, each press looks at other parts of it chosen at random. Every mix joins songs you play often with others that seldom sound. What you heard in the last 12 hours and what was already coming next wait while there are other songs. If there are too few, it also looks in your Liked Songs and playlists. It never repeats a song within a mix. If you click several times quickly, the last click wins. The song that is playing is not cut: Aura sends the mix to Spotify when it ends, or when you press **Next**. There may be a short pause between the two songs. Until then the mix only exists in Aura, so you will not see it on your phone, and it is lost if you exit Aura while another device plays. The mix replaces the playback queue without editing your saved playlists.

### Viewing the queue

**Queue** opens with the list icon next to the microphone or with **Ctrl + Q**. The panel fades in over the bottom bar. Scroll with the wheel or the arrows and press a song to jump to it. Your Liked Songs have a heart, and hovering over any other song lets you save it. The hearts come from what this PC already knows, and Aura asks Spotify once for the next 40 songs. The **List** tab appears when Aura knows the original selection, and shows the songs it has loaded. If you choose a song from a queue without context, Aura sends that song and the following ones to Spotify. To close the panel use **Esc**, the X or a click outside.

### Changing the queue

Hover over a song. Drag the three lines to move it or press the X to remove it. Right-click offers **Play next** and **Remove from queue**. Spotify does not allow editing the queue, so Aura sends it a complete new one when the song ends, without cutting it. **Undo** in the notice or **Ctrl + Z** takes back the last changes, one by one, until the song ends or you shuffle or play something else. The changed queue has at most 78 songs. The saved playlist does not change.

### Saving the mix or the queue

The list icon with a **+**, at the top of the panel, creates a private playlist with what is playing and what follows. In the **List** tab it saves the original list Aura has loaded. The name comes filled in and you can change it.

### Fade between songs

In **Settings → Playback** move the bar up to 8 seconds. The drawing above it shows how the two songs change. The song gets quieter at the end and the next one rises. They do not overlap, because Spotify does not allow other apps to do that. It only works on Aura PC and does not change your volume. Albums are left out unless you turn on **Fade in albums too**.

If a playlist has **Mix** turned on in Spotify, Spotify joins its songs and Aura leaves out its own fade. An infinity sign with the colours of Spotify appears next to the song that plays, and with the word **Mix** on the page of the playlist. Spotify does not tell other apps which playlists have it, so Aura learns it when Spotify changes the speed of a song to match the one before, usually in the first changes of song, and remembers it. After twelve changes in a row without that, it takes the label away. It needs Aura PC and the order of the playlist: with the shuffle of Aura or the DJ, Spotify receives separate songs.

### Equalizer

It is in **Settings → Equalizer** and only changes the music of Aura PC. Other programs sound the same. It needs two Windows programs, and the page guides you step by step:

1. Install [VB-CABLE](https://vb-audio.com/Cable/) as administrator and restart. It is donationware. If Windows chooses it as the output, choose your speakers again.
2. Install [Equalizer APO](https://sourceforge.net/projects/equalizerapo/), which is free. Tick only **CABLE Input** and restart.
3. In the sound panel, open **CABLE Output → Properties → Listen** and turn on **Listen to this device**.

Then turn on **Use equalizer**, choose a preset or drag the ten points. If music is playing when you turn it on, you will hear the change the next time you open Aura.

## Songs and artists

### Now playing

**Now playing** brings the cover and the lyrics together. Press the title, the microphone or Ctrl + L. If there are timings, Aura highlights the current line and, when available, the words as they are sung. Press a line to jump to that moment. If you scroll, Aura returns to the current line after three seconds. If there is only text, you can read it at your own pace.

**Full screen** shows only the cover and the lyrics, larger, for a television or a second monitor. Press **F11** or the button at the top right of Now playing. It opens on the screen where the window is. The player and the pointer leave after a moment and return when you move the mouse. The screen stays on while music plays. Esc returns to the page where you were.

Behind the lyrics there are clouds with the colours of the cover. They move with the music and stop in pause. In **Settings → Appearance** you can make them softer or turn off the light of the cover. If Windows has its animation effects off, they stay still.

The **mini player** (Ctrl + M) shows the line that is sung while a song with timings plays. Move the pointer over it to see the controls. In pause, or without timed lyrics, the controls stay. You can turn it off in **Settings → Lyrics**.

While this view or the mini player is open, Aura asks [LRCLIB](https://lrclib.net/docs), a free service, and sends it the title, artist, album and length. If there are no timed lyrics for your edition, it uses those of another edition by the same artist with almost the same length, but never mixes the original with a live, acoustic, remixed or sped up one. You can turn off other editions or adjust the timing in **Settings → Lyrics**. The adjustment applies to every song. **+** makes the lyrics later, **−** makes them earlier, and pressing the time returns to normal. Some songs have no lyrics. In that case you can look for them in Musixmatch from the browser.

### Credits

They are in **Now playing** and in the right-click menu of each song. They show artists, album, date, label and rights. Writers and producers are only shown in Spotify.

### Artists

Press the artist's name in the bottom bar, Now playing or a row. If there are several performers, the first one opens. You can also type the name in Search and choose **Artists**. The page opens with a large photo and the name over it. If the image is missing, a neutral icon appears. Below it are up to ten **Featured** songs, and further down the **Discography**. You can see everything, only **Albums** or only **Singles and EPs**. Press a record to open it. **Follow** adds the artist to your collection, and the heart of an album saves it. The featured songs follow the order of Spotify's search, which no longer gives personal apps an artist's most played songs. They are not a ranking.

### Long titles

If the name of the song does not fit, it moves from right to left in the player and in Now playing. In lists, hover over the row to read the full title. Aura respects the Windows option to reduce animations.

### Global play counts

The [public Spotify API](https://developer.spotify.com/personal/documentation/web-api/reference/get-track) does not include a song's worldwide plays. Aura offers an optional integration with [Spotontrack](https://www.spotontrack.com/api-documentation). You need a plan and an API key from that service. If you have them, go to **Settings → Keys and services → Spotontrack**, enter the key and press **Save**. Do not use your Soloist key or your Spotify password.

When you open an artist's page, Aura sends Spotontrack the ISRC code of the featured songs to ask for the latest published total. Each different recording can use up your plan's quota. The figures may be delayed. A dash means there is no data for that recording. The key is kept encrypted on this PC until you press **Delete key**. Signing out of Spotify does not delete it. When the option is off, the column is hidden and Spotontrack is not contacted. Aura no longer records personal plays.

## The app

### When the headphones disconnect

With the music on Aura PC, Aura pauses it when your headphones are unplugged or turn off, so that it does not go on through the speakers. It also works with USB and Bluetooth speakers. Choosing another output in Windows does not pause, and music on your phone or another device is never touched.

In **Settings → Playback** you can turn it off, or turn on **Continue when they return**. Then the music goes on when the same headphones come back within 30 minutes, but only if Aura paused it and you did nothing meanwhile. Some PCs do not tell Windows when a cable is unplugged, and there Aura cannot know it.

### Menu, links and sleep timer

The right-click menu shows at the top the song, playlist or artist it refers to. On a song, it lets you add it to the queue, start a DJ mix from it, save it, go to its artist or album and copy the link. On a playlist or an album, it lets you play it without opening it. In **Search** you can paste a Spotify link to open it. In **Settings → Playback** the bar of the sleep timer stops the music after up to two hours, and the page says at what time. **When this song ends** stops it there. Aura remembers the size and position of the window.

### Closing the window

If music is playing on Aura PC, it continues and Aura stays next to the clock. Click it to come back, or right-click to pause, change song or **Exit**. If nothing is playing, Aura closes. You can turn this off in **Settings → On this PC → Keep playing when closed**.

### Settings

**Settings** has four groups:

- **You.** Your account, and the keys and services that Aura uses, with the state of each one.
- **Music.** Playback, equalizer and lyrics.
- **App.** In **Appearance** you choose the dark or light theme, or the one of Windows, the light of the cover, the button of the DJ, the size of the interface and the animations. In **Language** you choose English, Spanish, Portuguese, French, German, Italian or the one Windows uses. **Keyboard** lists the shortcuts. In **On this PC** you can open Aura with Windows, clear the covers and delete what the DJ learned.
- **Aura.** How to contact its author, the version, the source code and the legal texts.

Each bar changes with the pointer. The size of the interface waits until you let go.

### Reporting a problem

In **Settings → Contact**, choose **Report a problem**, write what happened and press **Open the email**. Your email app opens with a message for the author of Aura, and you send it. Below the text you see what Aura adds: versions, language, the state of Soloist and of the sound, and the kind of the last errors. It has no songs, names of devices, keys or account data. **Copy** lets you send it another way. **Suggest an idea** and **Something else** open the same form and add nothing to your text.

### Without a connection

**No connection** appears in the top bar, in the place of **Update**, while your PC cannot reach the Internet. It goes away by itself a few seconds after the connection comes back.

Meanwhile Home, the Collection and Liked Songs show what your PC saved last. Playlists and albums show their songs only if you opened them since Aura started. When the connection returns, what was missing loads by itself.

**Spotify is having issues** appears there when you have Internet but Spotify fails several times in a row. Aura asks again every 15 seconds and removes the notice when Spotify answers.

### Updating

When Aura opens, every 15 minutes, and when you come back to its window after a while, it asks GitHub whether there is a new version. If there is, it downloads it in the background, about 1.4 MB, and checks that its author signed it. **Update** appears in the top bar when it is ready. Nothing is installed until you press it. One click closes Aura, replaces it and opens it. The music stops for a few seconds and then continues on Aura PC. The previous version stays next to the app, in a folder that ends in `-previous`.

Updates change Aura, but not the .NET that the setup installed. To renew .NET too, download and open the latest `AuraSetup.exe`.

In **Settings → About Aura** you see your version, and **Check** looks for a new one at once.

### Covers

**Covers** are kept temporarily in `%LOCALAPPDATA%\AuraMusic\Portadas`. The image cache holds up to 24 MB and reuses files for seven days. It is cleaned as new covers arrive. It contains no songs or credentials.

## Limits and requests

### Spotify's limits

Spotify can stop answering part of Aura for seconds or for hours. If it is up to ten seconds, Aura waits and repeats the request. If it is longer, the page says what is missing, when it returns and how long is left, and loads by itself at that time if it is still open. Home hides the missing sections without a notice. The rest of the app keeps working.

### Requests to Spotify

With the Aura PC output, Aura asks Soloist what is playing and sends it pauses, skips and volume, without using Spotify requests. With another device it asks Spotify every 15 seconds, or every 30 if nothing is playing, so a change made on your phone may take that long to appear. Aura keeps the music used by the DJ encrypted on your PC and renews it once a day. A song you save today may not enter the mix until tomorrow. If you change a Liked Song on your phone, the heart updates within ten minutes. Signing out deletes what was saved.

Spotify can stop answering one kind of request from Aura for a while. A notice shows until when, and the rest keeps working. If it affects the player, you can play, pause, change song and adjust the volume on Aura PC. A song chosen from a list will be followed by recommendations.

### Quick palette

Press **Ctrl + K** anywhere and type. Aura finds actions, your playlists, albums and artists, songs and settings by name, without minding accents. Move with the arrows and press Enter, or click. It only looks at what is already on this PC, so typing here asks Spotify for no results. The songs are those of Liked Songs once that list has loaded whole, the ones the DJ mixes, and the ones on the page and in the queue. Albums and artists appear after you open them in **Collection**.

The last row searches for the same text in Spotify. Pressing **Ctrl + K** again does that too.

### Palette over other apps

Turn it on in **Settings → Keyboard**. From then on **Ctrl + Alt + K** opens a small palette over whatever app you are using, in the middle of its screen, without opening the window of Aura. It works while Aura runs, also minimised or next to the clock. It finds songs, playlists, albums and artists, and before you type it shows what you opened last from Search.

| Key | Action |
| --- | --- |
| Enter | Play the row. A Liked Song goes on with the ones after it |
| Shift + Enter | Add the song to the queue |
| Ctrl + L | Save the song to Liked Songs, or remove it. The palette stays so that you see the heart |
| ↑ or ↓ | Choose a row |
| Esc | Close |

After playing or adding to the queue it closes and the keyboard returns to your app. If Spotify answers with an error, the palette stays and tells you. Typing asks Spotify for nothing. The last row makes one search in Spotify and shows the results there.

You can change its keys with **Change keys**. Use two of Ctrl, Alt and Shift with a letter, a number, Space or F1 to F24. Aura tells you if another app already has them, and does not accept keys that write a character on your keyboard, such as those of @ or €.

## Shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl + K | Quick palette. Press it again to search Spotify |
| Ctrl + Alt + K | Palette over other apps. Off until you turn it on in Settings |
| F11 | Full screen |
| Ctrl + Q | Show or hide the queue |
| Ctrl + Z | Undo the last change to the queue |
| Ctrl + L | Now playing |
| Ctrl + A | Select the whole list |
| Ctrl + J | Go to the playing song in its list |
| Ctrl + M | Open or close the mini player |
| Space | Pause or resume outside text fields |
| Ctrl + ← or → | Previous or next |
| Ctrl + ↑ or ↓ | Raise or lower the volume. The wheel over the volume also works |
| Alt + ← or the mouse side button | Go back to the previous page |
| Right-click | Options of a song, playlist, album or artist |
| Media keys | Pause, previous or next, also with Aura in the background |
| Aura in the taskbar | Hover over its icon to see previous, pause and next under the preview |
| Ctrl + Alt + A | Show or hide Aura, if you turn on global shortcuts |
| Ctrl + Alt + L | Save to Liked Songs, if you turn on global shortcuts |
| Tab, Shift + Tab and Enter | Move through controls and activate them |
| Esc | Go back to the previous page, expand the mini player or leave full screen |

## More information

- [Installation and common problems](install.md)
- [Privacy](../PRIVACY.md)
- [Security](../SECURITY.md)
