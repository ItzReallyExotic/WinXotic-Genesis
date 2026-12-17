using System.Diagnostics;

namespace GHelper.Library;

internal static class EmulatorProfiles
{
    private sealed record Definition(string Name, string Arguments, string Extensions, string Platform, params string[] Executables);

    private static readonly Definition[] Standalone =
    [
        new("Citra", "{rom}", "3ds cci cxi 3dsx elf axf app", "Nintendo 3DS", "citra", "citra-qt"),
        new("Cemu", "-g {rom}", "rpx wud wux wua", "Wii U", "cemu"),
        new("RPCS3", "{rom}", "bin", "PlayStation 3", "rpcs3"),
        new("KytyPS5", "--game {rom}", "bin elf zar", "PlayStation 5", "kyty_emulator", "KytyPS5"),
        new("Eden", "{rom}", "nsp xci nro", "Nintendo Switch", "eden", "eden-cli"),
        new("Yuzu", "{rom}", "nsp xci nro", "Nintendo Switch", "yuzu", "yuzu-cmd"),
        new("Ryujinx", "{rom}", "nsp xci nro", "Nintendo Switch", "ryujinx", "ryujinx.ava"),
        new("xemu", "-dvd_path {rom}", "iso", "Xbox", "xemu"),
        new("DuckStation", "-batch {rom}", "cue chd iso img mds pbp ccd m3u", "PlayStation",
            "duckstation", "duckstation-qt", "duckstation-qt-x64-ReleaseLTCG"),
        new("Dolphin", "-b -e {rom}", "iso gcm rvz wia wbfs gcz ciso", "GameCube / Wii", "dolphin", "Dolphin Emulator"),
        new("PCSX2", "-batch -- {rom}", "iso chd cso zso bin cue gz", "PlayStation 2", "pcsx2", "pcsx2-qt", "PCSX2 Emulator"),
        new("PPSSPP", "{rom}", "iso cso chd pbp", "PlayStation Portable", "ppsspp", "PPSSPPWindows", "PPSSPPWindows64"),
        new("Xenia", "{rom}", "iso xex", "Xbox 360", "xenia", "xenia_canary", "Xenia Canary"),
    ];

    internal static EmulatorScan? TryDetect(string emulator, string romDirectory)
    {
        var version = FileVersionInfo.GetVersionInfo(emulator);
        string[] identifiers = [Path.GetFileNameWithoutExtension(emulator), Path.GetFileNameWithoutExtension(version.OriginalFilename) ?? "",
            version.ProductName ?? ""];
        foreach (var identifier in identifiers)
        {
            var match = Standalone.FirstOrDefault(definition => definition.Executables.Contains(identifier, StringComparer.OrdinalIgnoreCase));
            if (match != null)
                return Profile(match.Name, match.Arguments, match.Extensions, match.Platform, emulator, romDirectory);
        }
        return null;
    }

    private static EmulatorScan Profile(string name, string arguments, string extensions, string platform,
        string emulator, string romDirectory) =>
        new(name, emulator, Path.GetDirectoryName(emulator)!, arguments, extensions, platform, romDirectory);

    internal static bool IsRetroArch(string emulator) =>
        Path.GetFileNameWithoutExtension(emulator).Equals("retroarch", StringComparison.OrdinalIgnoreCase);

    internal static EmulatorScan[] DiscoverRetroArchCores(string emulator, string romDirectory, CancellationToken token)
    {
        string directory = Path.GetDirectoryName(emulator)!;
        var config = ReadOptions(Path.Combine(directory, "retroarch.cfg"));
        string cores = ConfiguredDirectory("libretro_directory", "cores");
        string info = ConfiguredDirectory("libretro_info_path", "info");
        if (!Directory.Exists(cores) || !Directory.Exists(info)) return [];
        var profiles = new List<EmulatorScan>();
        foreach (var core in Directory.EnumerateFiles(cores, "*_libretro.dll"))
        {
            token.ThrowIfCancellationRequested();
            string id = Path.GetFileNameWithoutExtension(core);
            var definition = ReadOptions(Path.Combine(info, id + ".info"));
            var extensions = (definition.GetValueOrDefault("supported_extensions") ?? "").Split('|')
                .Select(value => value.Trim().TrimStart('.'))
                .Where(value => value.Length is > 0 and <= 12 && value.All(char.IsAsciiLetterOrDigit))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (id.Equals("scummvm_libretro", StringComparison.OrdinalIgnoreCase))
                extensions = extensions.Where(ext => ext.Equals("scummvm", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (extensions.Length == 0) continue;

            string platform = definition.GetValueOrDefault("systemname") ?? "RetroArch";
            string name = definition.GetValueOrDefault("display_name") ?? id;
            bool inspectZip = !extensions.Contains("zip", StringComparer.OrdinalIgnoreCase) &&
                !string.Equals(definition.GetValueOrDefault("block_extract"), "true", StringComparison.OrdinalIgnoreCase);
            profiles.Add(Profile(name, $"-L \"{core}\" {{rom}}", string.Join(' ', extensions), platform, emulator, romDirectory)
                with { CorePath = core, InspectZip = inspectZip });
        }
        return profiles.OrderByDescending(profile => Preference(profile, romDirectory))
            .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

        string ConfiguredDirectory(string key, string fallback)
        {
            string configured = config.GetValueOrDefault(key) ?? "";
            return configured is "" or "default" ? Path.Combine(directory, fallback)
                : Path.GetFullPath((configured.StartsWith(":/", StringComparison.Ordinal) || configured.StartsWith(@":\", StringComparison.Ordinal)) ? configured[2..] : configured, directory);
        }
    }

    private static Dictionary<string, string> ReadOptions(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return result;
        try
        {
            if (new FileInfo(path).Length > 1024 * 1024) return result;
            foreach (string line in File.ReadLines(path))
            {
                int separator = line.IndexOf('=');
                if (separator <= 0 || line.TrimStart().StartsWith('#')) continue;
                result[line[..separator].Trim()] = line[(separator + 1)..].Trim().Trim('"');
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return result;
    }

    private static int Preference(EmulatorScan profile, string directory)
    {
        var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory)).ToUpperInvariant();
        string? preferred = folder switch
        {
            "GBA" or "GAME BOY ADVANCE" => "mgba_libretro",
            "N64" or "NINTENDO 64" => "mupen64plus_next_libretro",
            "DS" or "NDS" or "NINTENDO DS" or "NINTENDO - DS" => "melondsds_libretro",
            "PS1" or "PSX" or "PLAYSTATION" => "swanstation_libretro",
            "SNES" or "SUPER NINTENDO" => "snes9x_libretro",
            "NES" => "fceumm_libretro",
            _ => null
        };
        return preferred != null && string.Equals(Path.GetFileNameWithoutExtension(profile.CorePath), preferred, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    internal static HashSet<string> Extensions(EmulatorScan scan) => (scan.Extensions ?? "")
        .Split([';', ',', ' ', '|'], StringSplitOptions.RemoveEmptyEntries)
        .Select(ext => "." + ext.TrimStart('.')).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal static bool ArchiveMatches(string path, HashSet<string> extensions, CancellationToken token)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        int candidates = 0;
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Length <= 0 || entry.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)) continue;
            string extension = Path.GetExtension(entry.Name).ToLowerInvariant();
            if (extension is ".cue" or ".m3u" or ".gdi" or ".ccd") return false;
            if (extensions.Contains(extension) && ++candidates > 1) return false;
        }
        return candidates == 1;
    }

    internal static bool IsGameFile(EmulatorScan scan, string path)
    {
        string file = Path.GetFileName(path);
        string? folder = Path.GetFileName(Path.GetDirectoryName(path));
        if (scan.Name == "RPCS3")
            return file.Equals("EBOOT.BIN", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(folder, "USRDIR", StringComparison.OrdinalIgnoreCase);
        if (scan.Name == "KytyPS5" && Path.GetExtension(path).Equals(".bin", StringComparison.OrdinalIgnoreCase))
        {
            if (!file.Equals("eboot.bin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(folder, "USRDIR", StringComparison.OrdinalIgnoreCase)) return false;
            string metadata = Path.Combine(Path.GetDirectoryName(path)!, "sce_sys");
            return !File.Exists(Path.Combine(metadata, "param.sfo")) || File.Exists(Path.Combine(metadata, "param.json"));
        }
        if (scan.Name == "Cemu" && Path.GetExtension(path).Equals(".rpx", StringComparison.OrdinalIgnoreCase))
            return string.Equals(folder, "code", StringComparison.OrdinalIgnoreCase);
        return scan.Name switch
        {
            "Xenia" when Path.GetExtension(path).Equals(".xex", StringComparison.OrdinalIgnoreCase) =>
                file.Equals("default.xex", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "default.xex")),
            "PPSSPP" when Path.GetExtension(path).Equals(".pbp", StringComparison.OrdinalIgnoreCase) =>
                !file.Equals("UPDATE.PBP", StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    internal static string Platform(EmulatorScan scan, string path)
    {
        if (scan.Platform != "GameCube / Wii") return scan.Platform;
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".wbfs") return "Wii";
        if (extension is not (".iso" or ".gcm" or ".rvz" or ".wia")) return scan.Platform;
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[120];
            int count = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            int offset = extension is ".rvz" or ".wia" ? 0x58 : 0;
            if (count >= offset + 32)
            {
                if (header.Slice(offset + 0x18, 4).SequenceEqual(new byte[] { 0x5D, 0x1C, 0x9E, 0xA3 })) return "Wii";
                if (header.Slice(offset + 0x1C, 4).SequenceEqual(new byte[] { 0xC2, 0x33, 0x9F, 0x3D })) return "GameCube";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return scan.Platform;
    }
}
