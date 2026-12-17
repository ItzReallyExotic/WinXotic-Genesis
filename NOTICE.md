# Project notices

WinXotic Genesis is based on the WinXotic RC6 codebase and on [G-Helper by Serge and contributors](https://github.com/seerge/g-helper).

The project is distributed under the [GNU General Public License v3](LICENSE), the existing license of the WinXotic codebase. The repository also includes the [upstream documentation](docs/README.md).

Bundled or referenced third-party components include .NET 10 runtime packages, WPF/WinForms, Microsoft.Win32.TaskScheduler, HidSharpCore, NAudio, FftSharp, NvAPIWrapper, System.Management, yt-dlp (downloaded at runtime), FFmpeg/FFprobe (installed or downloaded at runtime) and Chiaki-ng (optional Exotic PlayStation download). See `DEPENDENCIES.md` and `upstream-components.json`.

## Upstream integration references

WinXotic's development adapters were reviewed against [Scarlett](https://github.com/Eltarras/scarlett), [Playnite](https://github.com/JosefNemec/Playnite), [Ludusavi](https://github.com/mtkennerly/ludusavi), and [RecompLauncher](https://github.com/elripalda/RecompLauncher). The reviewed commits, license identifiers and official distribution sources are listed in upstream-components.json. The Recompiled Games adapter reads existing installations and does not bundle the upstream launcher, game binaries, ROMs or assets.
