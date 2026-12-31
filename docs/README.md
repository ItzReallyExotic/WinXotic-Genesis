# Set up WinXotic Genesis

The 2.2.9 Windows packages are unsigned. The installed updater cannot verify this installer. Upgrade manually in the existing installation folder after checking the hash and quitting Genesis and Axiom. Check [latest release](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/latest) for available builds.

[Downloads](../README.md) · [Audio and Streamlabs](../mixer/Readme.txt) · [Verification](Verification.md) · [Build](Build.md)

### Genesis for Windows x64

[Download WinXotic-Genesis-Setup-v2.2.9.exe](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.9/WinXotic-Genesis-Setup-v2.2.9.exe) · [Release notes](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.2.9) · [Checksums](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.9/SHA256SUMS-v2.2.9.txt)

**Genesis 2.2.9 installer SHA-256**

`d5dd46dfe09f3b8c699370778590ba71453870013c740baae1c94a187d184865`

For the current Windows x64 installer, open [Latest release](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/latest) and select the **Setup** executable matching the release tag. For v2.2.9, choose **WinXotic-Genesis-Setup-v2.2.9.exe**. The source archives are for building from source. The standalone Mixer has its own version number.

The original bundled guide predates the package upload. Use the current links above. Check saved microphone choices after upgrading. Enable only the sends you want.

### Mixer only

[Download standalone Mixer 1.0.4](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/download/v2.2.5/WinXotic-Mixer-Setup-1.0.4-x64.exe) for Windows 11 x64. Genesis is optional. Quit any running mixer, compare its SHA-256 with the [Mixer release](https://github.com/ItzReallyExotic/WinXotic-Genesis/releases/tag/v2.2.5) and open the installer. Keep the audio device check selected for guided setup. The installer includes the .NET runtime. New virtual audio setups need internet access for Potato and Windows approval for driver installation.

### First launch

1. Exit running copies and save your settings. Compare the downloaded file with SHA256SUMS-v2.2.9.txt using `Get-FileHash .\WinXotic-Genesis-Setup-v2.2.9.exe`. The apps and installers are unsigned. For portable use, extract the whole ZIP.
2. Start Genesis on your Ally or Ally X. Configure optional controller isolation in Game tools before starting a game. Turn it off there if input stops reaching games.
3. Choose **Mixer** in Genesis setup and select separate VOD tracks if needed. New installs use [Voicemeeter Potato](https://vb-audio.com/Voicemeeter/potato.htm) directly. Keep a working VB-CABLE. Approve each vendor installer separately and click Install once. Restart manually when prompted. If verification does not resume at sign-in, open **Mixer audio setup**. Genesis verifies supported playback names automatically. Standalone Mixer 1.0.4 also runs these checks.
4. Choose physical headphones or speakers below the faders. Check Windows defaults under **Assignments**. Leave the mic muted until you verify its destinations. For Bluetooth stereo, choose a built-in or USB mic in Mixer and Windows communications. Opening a headset call mic in any app can lower playback quality.
5. Start one mixer. In Genesis, **Expand** and **Dock** switch views. Preview the mix and check the receiving app before going live. Use **Pause routing** before quitting if you need to restore Windows routes.

### Know the signal path

Virtual routes support independent gains. Direct Windows session volume can affect multiple captures. Browser, Music and custom channels can share Apps. System can silence an external send when an excluded app shares the source. Avoid duplicate Desktop Audio or raw mic capture. If audio goes silent, select physical playback in Windows and reset affected app outputs to Default.

### Hardware

Exit other controller apps before connecting one Mix Create over WinUSB. Check **Settings → Mixer connections**. Release it with **Disconnect BEACN Mix Create** before switching apps. The picture shifts every minute, dims after three idle minutes and goes black after ten. Display rest also works on demand. Discovery of other mixer software does not imply control. Wave Link 3 discovery is experimental and read-only.

Tested on a configured Ally. Fresh setup and driver reboot remain unverified. See [test scope](Verification.md).
