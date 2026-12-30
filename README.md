# WinXotic Genesis 2.2.3

![WinXotic Genesis](docs/winxotic-banner.jpg)

**[Download WinXotic Genesis for Windows x64](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.3/WinXotic-Genesis-Setup-v2.2.3.exe)**

The Ally and Ally X app includes the Side Hub, game library, power profiles and audio mixer. You only need the Genesis installer for handheld use.

| Other downloads | What to choose |
| --- | --- |
| [Standalone Mixer 1.0.1](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.3/WinXotic-Mixer-Setup-1.0.1-x64.exe) | Desktop audio mixing without the handheld software |
| [Portable Genesis](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.3/WinXotic-Genesis-Portable-v2.2.3.zip) | Extract the whole folder before opening WinXoticGenesis.exe |
| [SHA-256 checksums](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.3/SHA256SUMS.txt) | Verify the downloaded files before installation |

## First launch

1. Back up your settings and exit any running copy. Download directly here because earlier update clients can skip large packages. The WinXotic apps and installers are unsigned.
2. Open **Mixer audio setup** for optional audio drivers. After restarting, choose **Apply WinXotic labels**. Keep a physical speaker or headset available. To set up VOD tracks, read the [audio guide](mixer/Readme.txt) before choosing a driver edition.
3. Set up controller isolation before starting a game. Install the optional controller drivers only if needed. The Game tools menu lets you turn isolation off again.

## Mixer connections

Genesis can drive one BEACN Mix Create over WinUSB. Exit other controller software first. Use **Mixer → Settings → Mixer connections** to see the connection and available Windows playback controls. Use **Disconnect BEACN Mix Create** to release it. Display protection shifts the picture every minute, dims after three idle minutes and shows black after ten. Press a page arrow to wake without changing levels.

For Bluetooth stereo, choose your built-in or USB microphone and set Windows’ communications input to the same mic. Auto skips recognized Bluetooth call inputs. Manually choosing a **Call audio** mic or opening it in another app can reduce headphone quality.

## Mixer controls

Select **Saved listening devices** to switch between speakers and headphones. The Ally volume buttons adjust the active listening device. **Personal** and **Audience** select which mix you hear.

Each channel has a left fader for Personal and a right fader for Audience. A cyan ∞ links the pair. Click it to separate the faders. Linking again keeps the gap you set, even after a fader reaches its limit. Keep the microphone muted until you have checked its destinations.

System is a shared Windows source. WinXotic can silence an external System send when an excluded app shares it. Check your recording before going live. Other software can write directly to shared output devices.

**Expand** opens a normal desktop window. **Dock** returns to the Side Hub. The Assignments tab changes Windows playback and recording defaults and lists active applications.

## Verification

Tested on a configured Ally. A clean Windows installation and driver reboot have not been tested. See the [verification report](docs/Verification.md) and [release notes](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.2.3).

The installer includes unmodified [Voicemeeter Banana](https://www.voicemeeter.com) and [VB-CABLE](https://www.vb-cable.com) from VB-Audio. Both are donationware and welcome contributions. [Potato](https://vb-audio.com/Voicemeeter/potato.htm) is a separate download for optional recording tracks.

## Source

See [build instructions](docs/Build.md), [third-party notices](NOTICE.md) and [GPLv3](LICENSE). Genesis and Mixer share the audio implementation in `app`. The separate desktop host is in `mixer`.
