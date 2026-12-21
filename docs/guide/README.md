# WinXotic walkthrough

This guide follows the menus in [WinXotic v2.0.0](https://github.com/ItzReallyExotic/WinXotic-Release/releases/tag/v2.0.0). Start with installation, then open the lesson for what you want to do. Each lesson gives you a result to check on your handheld.

[Back to the WinXotic homepage](../../README.md) · [Download WinXotic for Windows x64](https://github.com/ItzReallyExotic/WinXotic-Release/releases/download/v2.0.0/WinXotic-v2.0.0-windows-x64.zip)

[Install](#1-install-and-open-winxotic) · [Import games](#2-add-your-games) · [Browse and organize](#3-browse-organize-and-launch) · [Trailers](#4-set-up-artwork-and-background-trailers) · [Performance HUD](#5-use-and-customize-the-performance-hud) · [Sidebar](#6-explore-the-sidebar-and-power-menu) · [Startup and updates](#7-start-at-sign-in-update-or-remove-winxotic) · [Troubleshooting](#8-troubleshoot-common-issues)

## 1. Install and open WinXotic

1. Download the **Windows x64 ZIP**. In File Explorer, open **Downloads**, right-click the ZIP, then choose **Extract All**.
2. Extract it to a permanent folder such as **Documents → WinXotic**. Open that folder and double-click **WinXotic.exe**. Keep the full folder together. The .NET runtime and AMD bridge are included.
3. Look for the **Performance** panel. If it opens in the background, click the crown in the notification area beside the Windows clock. The hidden icons arrow may reveal it. With the default hotkey, **Ctrl+Shift+F12** also toggles the HUD.
4. Select **Home & Game Library → Open fullscreen library**. **Return to WinXotic** takes you back to the HUD.

**Check your setup.** You should be able to open the HUD, enter the fullscreen library, and return to Performance even before adding games.

The release targets Windows x64 and was verified on the ROG Ally X. Legion Go and Steam Deck owners running Windows can try the library and general controls. Hardware features depend on the model and Windows drivers. SteamOS is outside this release.

## 2. Add your games

<details>
<summary><strong>Add a Windows executable or folder</strong></summary>

1. In the fullscreen library, click **Add game** and select the game's `.exe`. Choose the executable that starts the actual game.
2. For several titles at once, open **Library tools → Bulk import → Scan PC folder**, select the folder, and wait for results.
3. Check the games or shortcuts you recognize, then select **Import selected**. A folder scan may also find setup or helper executables, so review the list before importing.

**Check your setup.** A new cover appears in **Games**. Choose **Game details** to confirm the title, then choose **Play game** when you're ready.

</details>

<details>
<summary><strong>Import installed Steam games</strong></summary>

1. Open **Library tools → Bulk import → Scan installed Steam games**.
2. Check the titles you want, or use **Select all**, then choose **Import selected**.
3. After the covers appear, give the media queue time to look up artwork, metadata, and matching trailers. Use **Library tools → Media and metadata** to check or retry the queue.

Steam launches still go through the Steam client. The scan finds locally installed games. Once a game is in WinXotic, uninstalling it in Steam leaves the entry and cached media available in the library. Use the **Installed** and **Uninstalled** filters to find it.

</details>

<details>
<summary><strong>Import ROMs with two selections</strong></summary>

1. Set up your emulator and confirm it can open one of your games on its own.
2. In WinXotic, open **Library tools → Bulk import → Import ROMs**.
3. Choose the folder containing your ROMs, then pick the emulator's `.exe`. WinXotic scans subfolders and imports compatible results. It saves the folder and emulator pairing for later scans.
4. Return to **Games**, select the console category, and open **Game details → Play game**. If a numbered disc set offers several launch actions, choose the disc you want.

Automatic setup recognizes **Dolphin, PCSX2, PPSSPP, and Xenia**. For an emulator WinXotic cannot recognize, use **Advanced emulator setup** to set the executable, arguments, extensions, platform, and ROM directory. Use your emulator's own documentation to check supported formats and setup requirements. In **Settings → Library and media**, turn on **Rescan saved ROM folders on open** to discover new files as you add them.

**Check your setup.** A disc set should be one entry with disc choices when its filenames or playlist identify the discs. Exact duplicates are skipped by normalized path, Steam app ID, or confirmed identical content for supported standalone ROM images.

</details>

<details>
<summary><strong>Bring in a Playnite export</strong></summary>

Open **Library tools → Bulk import → Open Playnite JSON export**. Select a supported JSON export, check the entries WinXotic recognizes, then choose **Import selected**. Keep referenced artwork or video sidecars in their original positions relative to the export during import. Review **Game options → Launch actions** on a few entries before relying on the imported shortcuts.

</details>

## 3. Browse, organize, and launch

| To do this | Open or press |
| --- | --- |
| Browse the full carousel | **Games**. Scroll with the wheel, click a cover, or use **Previous** and **Next** to change pages. |
| Open a game's actions and info | **Game details**. View the title and playtime, launch, watch a cached trailer, or change its favorite status. |
| Find what you played | **Recent** shows games WinXotic has recorded as played. |
| Pin a favorite | **Game options → Toggle favorite**. The **Favorites** view shows it. |
| Create a collection | **Game options → Manage collections**. Enter a name and choose **Add to collection**. Open it later from **Collections**. |
| Move a game out of a collection | Open the same game menu, choose the collection, then select **Remove from collection**. |
| Search, sort, or switch to a grid | Open **Library tools**. Use the search box, platform and source filters, installation filter, cover-row or grid selector, and sort control. |
| Correct a console category | **Game options → Change platform**. The category rail uses installed logo art when it has a match. Other categories show text badges. |
| Correct game information | **Game options → Edit metadata**. To look for missing fields automatically, choose **Refresh metadata**. |
| Correct a launch or add a disc choice | **Game options → Launch actions**. Review its executable, shortcut, storefront, or emulator target. Only use a trusted script when you know what it runs. |
| Change the library look | **Library tools → Appearance → WinXotic Default** or **TrailerLovers**, then **Apply**. |

### Controller and keyboard

- **D-pad** moves the selection. In fullscreen browsing, **A** on a cover opens game details. **B** backs out, **X** opens media actions, and **Y** opens game options.
- **LB / RB** switch between Games, Recent, and Favorites. **Start** switches between fullscreen browsing and library tools, or moves focus between the library controls and covers.
- With a keyboard, use the **arrow keys** on covers, **Enter** to open game details, **F11** to switch the layout, and **Escape** to return. The mouse also works throughout the library.

**Try it.** Mark one game as a favorite, add it to a collection called “Weekend,” and find it from both views.

## 4. Set up artwork and background trailers

### Start with one trailer

1. Select a game and open **Game options → Automatically find trailer**. Keep the library open while the queue works. Automatic matching depends on the title and what's available from the provider.
2. For an exact match you want to choose yourself, use **Search for trailer**. Preview the candidate, select it, then choose **Use selected trailer**.
3. When the file is cached, select the game and stop moving through the carousel. Fullscreen browsing enters cinematic mode after the configured idle time. **Play trailer** starts a cached video manually. **Stop trailer** returns the artwork to the background.

### Add or replace media yourself

- **Game options → Game artwork** lets you manage supported cover, banner, and logo art. Choose art for the part of the library you want to change.
- **Game options → Import local video** accepts **MP4, M4V, and WMV** files. **Add trailer URL** and **Replace trailer** accept supported HTTPS sources you have permission to use.
- **Game options → Remove trailer** detaches the video from the entry. Use **Manage media storage** to see cleanup options for unused cached files.

### Tune playback and storage

Open **Trailer settings** from fullscreen or **Settings → Library and media** from the HUD. The tabs cover the following.

| Tab | What to adjust |
| --- | --- |
| **Trailer Settings** | Background autoplay, sound, volume, looping, stop on loss of focus, selection delay, fullscreen idle delay, dimming, and panel opacity. |
| **Downloads and Storage** | Automatic caching, preferred quality, source priority, storage limit, and the destination for new trailer downloads. |
| **Metadata and Providers** | Automatic metadata, provider priority, and optional credentials. SteamGridDB and IGDB credentials are optional for the basic setup. |
| **Media Tools** | Tool status, existing executable paths, updates, and **Repair / Reinstall**. |

Use **Pause downloads and autoplay on battery** if you want to wait until you're plugged in. Active playback stops when you leave the library. Existing videos remain in their original cache when you change the folder for new downloads.

### Manage several games at once

Open **Library tools → Media and metadata** to **Download all missing trailers**, **Refresh all game metadata**, pause or resume work, retry failed items, or repair dependencies. To target a few games, use **Game options → Mark for bulk download** on each one, then choose **Download trailers for selected games**. A game's options also let you cancel its queued media.

WinXotic can set up FFmpeg and FFprobe when a supported adaptive trailer needs them. Standard MP4s can use direct downloading. If a trailer has no usable match, the library can still display artwork. See the [media reference](../phase-4.1-media.md) for provider and storage details.

## 5. Use and customize the Performance HUD

Start at **Performance → All**, then use the category tabs to narrow the controls. Some tiles expand to reveal their controls. Hardware support determines what appears and what can be applied.

| Area | What to try |
| --- | --- |
| **Power profiles** | Pick a profile such as Silent, Balanced, or Turbo when available. Change one setting at a time so you can compare behavior. |
| **Fans + Power** | Open this tile for the current profile's available fan, temperature, and power-limit controls. Start with the device defaults and test changes before relying on them in a game. |
| **CPU Boost** | Use the CPU Boost tile to view or change the current setting. |
| **Dynamic TDP and FPS Limit** | In **Frames** or **System**, choose the exposed target FPS for Dynamic TDP. **FPS Limit** is a separate control. On supported hardware it can follow your internal display's refresh rate. |
| **Display** | Use **Display**, **Refresh Rate**, **Brightness & Color**, and **HDR / Auto HDR settings**. WinXotic saves the resolution automatically when Windows reports the requested mode and the layout fits. Otherwise it requests the previous mode. |
| **GPU and Scaling** | Check the reported **AFMF**, **RSR**, and **RIS** states. A control shown as unavailable depends on hardware or driver support. |
| **Lossless Scaling** | Run one Lossless Scaling instance. Check the detected shortcut or set a manual override in Settings. Alt+S is only the fallback when the settings file is absent. Focus the game and open the HUD before each toggle. If focus changes, reopen over the game. Confirm the actual scaling state in Lossless Scaling. |
| **Battery** | Expand **Battery details** for charge, runtime, and supported charge-limit controls. Some controls require administrator access. |
| **Controller** | Expand **Controller settings** for supported gamepad, mouse, button, and lighting options. |
| **Extra** | Open the dialog for additional controls. Review the labels on your device before changing startup behavior, hotkeys, or hardware settings. |

To move tiles, open **Edit layout**, drag a tile into a new position or onto a category tab, then leave edit mode. **Reset** in edit mode restores the standard arrangement. In **Settings → Cosmic theme**, set the accent and HUD opacity. **Keep Performance HUD on top** and **Limit hardware overlay to games** are in **Settings → HUD and overlay**.

**Try it.** Move one Performance tile, switch away and back, then use **Reset** if you prefer the original order.

## 6. Explore the sidebar and power menu

| Page | What it does |
| --- | --- |
| **Home & Game Library** | Opens the fullscreen library and Steam Library. For quick Windows launch entries, use **Add game executable**, select the entry, and choose **Save game profile** to assign a supported power profile. |
| **Performance** | Groups device controls and quick readouts. **Performance Overlay** is the hardware readout overlay. |
| **Screenshots & Recording** | **Take a screenshot**, **Toggle game recording**, and **Open Xbox Game Bar** send Windows Game Bar commands. If they do nothing, check that Xbox Game Bar is available and enabled. |
| **Social** | Opens Discord and Steam Friends through their respective browser or client entry points. |
| **Media** | Sends playback and volume commands to Windows. Open Spotify and start a track to enable the widget's available controls. The widget can be enabled in **Settings → Library and media**. |
| **App Shortcuts** | Use **Add application** to select a Windows executable, choose it from the list, and use **Launch**. **Remove shortcut** removes the WinXotic entry. |
| **Browser** | Opens a web address in your default browser. |
| **Tools** | Shows utilities and supported device features such as AniMe Matrix or rear lighting when available. |
| **Settings** | Contains appearance, overlay, keyboard and lighting, library settings, startup, and application information. |
| **Power menu** | Opens **Hide HUD**, **Lock Windows**, **Sleep**, **Restart**, and **Shut down**. Save your work before choosing a Windows power action. |

### Driver & Firmware Center

Open **Settings → Drivers & Firmware** or **Tools → Drivers**. The center checks the ASUS catalogs for the detected model each time you open it. Choose **Check now** to refresh. The **Drivers** and **Firmware** filters show installed and published versions side by side.

| Color | Status | Meaning |
| --- | --- | --- |
| Green | Up to date | The installed version matches or exceeds the listed release. |
| Blue | Pending | Download, setup or restart verification is pending. |
| Red | Needs update | A matching component has a confirmed newer version. |
| Gray | Review | Versions are missing or cannot be compared reliably. |

Use **Download** to fetch a supported ASUS package in WinXotic. **Run setup** opens the verified vendor installer. Follow its prompts. Save work first and keep AC connected for firmware. Check again after restarting. A failed check is incomplete. It does not mean every component is current.

## 7. Start at sign-in, update, or remove WinXotic

**Start automatically.** Keep the extracted build in a permanent folder. Open **Settings → Startup → Run on Startup**. WinXotic registers a Windows sign-in task that starts the app in the background. Click the tray crown or use the HUD shortcut to open it after sign-in. Clear **Run on Startup** if you want to open it manually.

**Update to another version.** Download and extract the new ZIP to a fresh folder. If you enabled startup, clear **Run on Startup** in the old build first. Right-click the tray crown and select **Quit**, then open the new build and re-enable startup if you want it. WinXotic normally keeps data in your Windows user profile, so keep the old folder until you've confirmed the library and startup work in the new one.

**Remove the app.** Clear **Run on Startup**, quit from the tray, and remove the extracted program folder. Keep a backup of your settings and media if you plan to return. The app folder and personal data are separate.

| Data | Default location |
| --- | --- |
| Settings and library | `%APPDATA%\GHelper\config.json` |
| Artwork | `%LOCALAPPDATA%\WinXotic\Artwork` |
| Trailers | `%LOCALAPPDATA%\WinXotic\Trailers`, unless you selected a different storage folder |
| Managed media tools | `%LOCALAPPDATA%\WinXotic\MediaTools` |

You can paste a folder path into the File Explorer address bar. Quit WinXotic before copying settings for a backup. If a portable `config.json` was set up beside the executable, back up that file as well.

## 8. Troubleshoot common issues

| Symptom | What to check |
| --- | --- |
| WinXotic opens with no window | Click the tray crown or use **Ctrl+Shift+F12**. At sign-in it can run in the background. |
| Windows says a file is missing | Extract the whole ZIP. Open the EXE from that extracted folder with its DLLs beside it. |
| You can't find an import button | In the fullscreen browsing view, choose **Library tools** or press **F11**. Reset any narrow filters if the imported game is out of view. |
| A Steam game isn't listed | The built-in scan uses local Steam installation records. Check that Steam sees the game as installed, then rescan. For a known game executable, you can also use **Add game**. |
| A ROM doesn't appear or launch | Confirm the emulator opens it directly. Review its supported file format, the saved folder, and required emulator setup. Use **Advanced emulator setup** when auto-detection doesn't recognize the executable. |
| A trailer or cover is missing | Try an exact game title in **Edit metadata**, then refresh metadata or manually choose a source. A provider may have no match for that game. |
| Trailer stays on artwork or has no sound | Use **Play trailer**. Check autoplay, cached file availability, volume, sound, and the battery option. If a known-good local video fails, check that Windows has the media playback component available. |
| Downloads stall or a tool is missing | Open **Media and metadata → Retry media downloads**. Use **Repair media dependencies** if needed. Check your network and the trailer storage limit. |
| A device control is absent | Check the device model and drivers. Many performance, lighting, charging, and controller actions are hardware-specific. |
| Another app keeps changing a profile | Check which utility is controlling that setting. Avoid applying the same power or fan controls concurrently from more than one program. |

If you report a problem, include the handheld model, Windows version, WinXotic release, the steps you tried, and the exact error message. Remove account details and credentials before sharing logs. [Open a GitHub issue](https://github.com/ItzReallyExotic/WinXotic-Release/issues)
