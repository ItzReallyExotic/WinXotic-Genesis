# WinXotic Genesis
**ROG Ally & Ally X · Windows 11 x64 · Genesis 2.2.9 · standalone Mixer 1.0.4**

Turn up the soundtrack in your headphones. Keep voice chat clear for the stream. Leave music out of the replay. Do it all from the same Side Hub you use to launch games and tune your Ally.

## Changes in 2.2.9

Windows volume keys control Personal Mix and leave Audience Mix independent. Settings groups everyday controls and utilities. Use LB and RB to move between the Side Hub sidebar and page controls while a game stays in front.

Screenshots save to Pictures / WinXotic / Screenshots. Preview uses the recognized game window. If Windows stops rendering, the player shows the last frame or waits for a new one. Game audio starts off and remembers your choice. Recording uses the selected game process and its children. Brief helper sounds may precede muting. The recorder does not add a microphone or system mix.

Axiom shows the background agent’s chat readiness and can reload its model on demand. Spoken replies follow the mixer listener. The wake cue can remain inaudible. Check the listening indicator before speaking.

These Windows x64 packages are unsigned. To upgrade, check the installer hash, exit Genesis and Axiom, then run Setup in the existing install folder. The installed updater requires a trusted publisher and cannot stage this installer.

## Windows downloads

**[Download Genesis 2.2.9 for Windows x64](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.9/WinXotic-Genesis-Setup-v2.2.9.exe)**　 [Download standalone Mixer 1.0.4](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.5/WinXotic-Mixer-Setup-1.0.4-x64.exe)　 [Portable edition](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.9/WinXotic-Genesis-Portable-v2.2.9.zip)　 [Genesis checksums](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.9/SHA256SUMS-v2.2.9.txt)

**Genesis 2.2.9 installer SHA-256**

`d5dd46dfe09f3b8c699370778590ba71453870013c740baae1c94a187d184865`

For the current Windows x64 installer, open [Latest release](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/latest) and select the **Setup** executable matching the release tag. For v2.2.9, choose **WinXotic-Genesis-Setup-v2.2.9.exe**. The source archives are for building from source. The standalone Mixer has its own version number.

**Choose one installer.** Genesis includes the mixer. Standalone Mixer runs on Windows 11 x64 without Genesis or an Ally and includes its own .NET runtime. The [Mixer download page](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.2.5) lists its checksum. Internet access is needed to download Potato for a new virtual audio setup.

**Home in 2.2.8.** Three trailers fit across the standard Side Hub. Scroll through recent games to the bottom and back to the first row. Drag the handle below Cinema to resize the movie. In Audio Mixer, check the selected microphone and saved sends.

**Display fix in 2.2.6.** Choose a resolution once in the Side Hub or fullscreen Display page. Genesis saves it automatically and checks Windows before refreshing the layout. Quit Genesis and Axiom before upgrading. The installers are unsigned. [Read the setup guide](docs/README.md) before installing drivers.

![WinXotic Genesis — Your handheld. Your rules.](docs/winxotic-banner.jpg)

## From launch to livestream

<table>
<tr><th width="45%">Side Hub</th><th>WinXotic Mixer</th></tr>
<tr><td><img src="docs/images/side-hub.png" alt="Recently played library and live handheld readings"></td><td><img src="docs/images/mixer.png" alt="Six color-coded channels and saved listening devices"></td></tr>
</table>

**Play from the couch.** Browse your library in fullscreen Home, import ROMs, watch trailers and jump back into recently played games. Reorder the Side Hub so your favorite controls open first.

**Tune the Ally mid-game.** Check CPU temperature, battery draw and fan speed. Adjust Sustained, Slow and Fast wattage independently or lock all three together. Controller isolation helps keep Hub navigation out of your game.

**Ask Axiom.** Use local voice controls to check hardware status. Axiom can speak directly to a physical listening device so its replies bypass the System mix. A room mic can still hear speakers.

## One game, two mixes, three optional VOD tracks

1. **Assign your apps.** Start playback and drag an active app onto Music, Chat, Game or Browser. Reorder channels by dragging their names.
2. **Set the balance.** Left controls Personal, right controls Audience. Unlink ∞, set Music to 70% for you and 40% for viewers, then relink. Turn yours down to 60% and theirs follows to 30%. The offset survives the fader limits.
3. **Decide who hears what.** Preview Personal or Audience with one click. Mute a channel for yourself, the audience, chat, VOD or everyone. Use the routing table to send different sources to each available track.
4. **Check the recording.** On an isolated Music route, leave Audience checked and clear Music from the VOD tracks. Record a short sample in Streamlabs and play back each track separately. [Set up capture and VOD](mixer/Readme.txt)

The mixer keeps routing with the HUD closed while Genesis runs. Switch between two saved listening devices. The Ally volume keys change listening volume without moving your stream faders. Light and Heavy mic filtering remember your selection.

## Four real knobs, even with the HUD hidden

<img src="docs/images/mix-create.png" width="680" alt="WinXotic LCD preview with four paired faders, app names, mute indicators and page controls">

*Rendered BEACN Mix Create display preview.*

Connect a supported **BEACN Mix Create** and turn a dial while you play. The device and HUD follow each other. Page through channels, see assigned apps under each dial and spot a mute by the red button. The display shifts, dims and rests during idle time. A page arrow wakes it without changing volume.

[Setup and device limits](docs/README.md) · [Test results](docs/Verification.md) · [Support](SUPPORT.md) · [Build from source](docs/Build.md) · [Credits](NOTICE.md) · [GPLv3](LICENSE)
