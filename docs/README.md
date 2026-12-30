# Set up WinXotic Genesis 2.2.3

[Downloads](../README.md) · [Audio and Streamlabs](../mixer/Readme.txt) · [Verification](Verification.md) · [Build](Build.md)

### First launch

1. Exit running copies and save your settings. Compare the downloaded file with SHA256SUMS.txt using `Get-FileHash .\WinXotic-Genesis-Setup-v2.2.3.exe`. The apps and installers are unsigned. For portable use, extract the whole ZIP.
2. Start Genesis on your Ally or Ally X. Configure optional controller isolation in Game tools before starting a game. Turn it off there if input stops reaching games.
3. Open **Mixer audio setup**. The installers include unmodified [Voicemeeter Banana](https://www.voicemeeter.com) and [VB-CABLE](https://www.vb-cable.com) from VB-Audio. Both are donationware and welcome contributions. Driver setup requires administrator approval. Restart Windows and select **Apply WinXotic labels**. Available ports depend on the driver edition. For optional VOD outputs use **Download VOD tracks** for [Potato](https://vb-audio.com/Voicemeeter/potato.htm). Follow the [edition change steps](../mixer/Readme.txt) first.
4. Choose physical headphones or speakers under **Saved listening devices**. Check Windows defaults under **Assignments**. Leave the mic muted until you verify its destinations. For Bluetooth stereo, choose a built-in or USB mic in Mixer and Windows communications. Opening a headset call mic in any app can lower playback quality.
5. Start one mixer. **Expand** and **Dock** switch views. Preview the mix and check the receiving app before going live. Use **Pause routing** before quitting if you need to restore Windows routes.

### Know the signal path

Virtual routes support independent gains. Direct Windows session volume can affect multiple captures. Browser, Music and custom channels can share Apps. System can silence an external send when an excluded app shares the source. Avoid duplicate Desktop Audio or raw mic capture. If audio goes silent, select physical playback in Windows and reset affected app outputs to Default.

### Hardware

Exit other controller apps before connecting one Mix Create over WinUSB. Check **Settings → Mixer connections**. Release it with **Disconnect BEACN Mix Create** before switching apps. The picture shifts every minute, dims after three idle minutes and goes black after ten. Display rest also works on demand. Discovery of other mixer software does not imply control. Wave Link 3 discovery is experimental and read-only.

Tested on a configured Ally. Fresh setup and driver reboot remain unverified. See [test scope](Verification.md).
