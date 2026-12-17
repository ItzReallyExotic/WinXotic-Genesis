using System.ComponentModel;
using System.Diagnostics;
using GHelper.UI;
using GHelper.Mode;

namespace GHelper.Streaming;

internal sealed class ExoticPlayStationPage : RForm
{
    private readonly SettingsForm hud;
    private readonly CancellationTokenSource life = new();
    private readonly Label status = new GHelper.UI.CosmicLabel() { Dock = DockStyle.Bottom, Height = 80, Padding = new Padding(10), AutoEllipsis = true };
    private readonly FlowLayoutPanel rows = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
        WrapContents = false, AutoScroll = true, Padding = new Padding(10) };
    private readonly ControllerComboBox consoles = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Registered console" };
    private readonly TextBox nickname = new() { PlaceholderText = "Registered console nickname", MaxLength = 120 };
    private readonly TextBox address = new() { PlaceholderText = "Console IP address or hostname", MaxLength = 253 };
    private readonly TextBox profile = new() { PlaceholderText = "Chiaki-ng profile name (optional)", MaxLength = 120 };
    private readonly ControllerComboBox display = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "PlayStation presentation" };
    private bool busy;

    internal ExoticPlayStationPage(SettingsForm owner)
    {
        hud = owner;
        Text = "Exotic PlayStation";
        ClientSize = new Size(500, 625);
        HiddenScrollbars.Attach(rows);
        Controls.Add(rows);
        Controls.Add(status);
        rows.Resize += (_, _) => { foreach (Control row in rows.Controls) row.Width = Math.Max(260, rows.ClientSize.Width - 45); };
        var heading = new GHelper.UI.CosmicLabel { Text = "PlayStation Remote Play", Font = CosmicTypography.Command, Height = 33 };
        Add(heading);
        void Field(Control input)
        {
            Add(new CosmicLabel { Text = input.AccessibleName, Height = 21, AutoEllipsis = true });
            Add(input);
        }
        Field(consoles);
        consoles.SelectedIndexChanged += (_, _) => { if (consoles.SelectedItem is string name) nickname.Text = name; };
        nickname.AccessibleName = "Registered console nickname";
        address.AccessibleName = "Console address";
        profile.AccessibleName = "Chiaki-ng configuration profile";
        nickname.Text = AppConfig.GetString("exotic_ps_nickname", "");
        address.Text = AppConfig.GetString("exotic_ps_address", "");
        profile.Text = AppConfig.GetString("exotic_ps_profile", "");
        Field(profile);
        Field(nickname);
        Field(address);
        display.Items.AddRange(["Use Chiaki-ng window settings", "Fullscreen", "Fullscreen zoom", "Fullscreen stretch"]);
        display.SelectedIndex = Math.Clamp(AppConfig.Get("exotic_ps_presentation", 1), 0, display.Items.Count - 1);
        Field(display);
        // Console names are scoped to the client profile. Keep edits only while the
        // page is open, and never offer one console's address under another identity.
        var drafts = new Dictionary<(string Profile, string Nickname), string>();
        (string Profile, string Nickname) Identity() => (profile.Text.Trim(), nickname.Text.Trim());
        var selected = Identity();
        void IdentityChanged(object? sender, EventArgs e)
        {
            var next = Identity();
            if (selected == next) return;
            if (selected.Nickname.Length != 0)
            {
                if (address.TextLength == 0) drafts.Remove(selected);
                else drafts[selected] = address.Text;
            }
            if (selected.Profile != next.Profile)
            {
                consoles.Items.Clear();
                Note("Profile changed. Refresh registered consoles for this profile.");
            }
            else if (consoles.SelectedItem is string prior && prior != next.Nickname) consoles.SelectedIndex = -1;
            selected = next;
            address.Text = drafts.GetValueOrDefault(next, "");
        }
        nickname.TextChanged += IdentityChanged;
        profile.TextChanged += IdentityChanged;
        PlayStationConsole Details() => new(nickname.Text.Trim(),address.Text.Trim(),profile.Text.Trim(),display.SelectedIndex);
        bool CurrentQuery(string client, PlayStationConsole snapshot, CancellationToken token)
        {
            if (IsDisposed || token.IsCancellationRequested) return false;
            if (snapshot == Details() && string.Equals(PlayStationBackend.Find(),client,StringComparison.OrdinalIgnoreCase))
                return true;
            Note("Client or console details changed. Refresh registered consoles again.");
            return false;
        }
        Button("Quick Connect", async token =>
        {
            var client = RequireClient();
            var details = Details();
            var args = PlayStationBackend.StreamArguments(details.Nickname, details.Address, details.Profile, details.Presentation);
            await RunClient(client, args, true, token, details);
        });
        Button("Refresh registered consoles", async token =>
        {
            var client = RequireClient();
            var details = Details();
            var hosts = await PlayStationBackend.RegisteredAsync(client, details.Profile, token);
            if (!CurrentQuery(client, details, token)) return;
            consoles.Items.Clear();
            consoles.Items.AddRange(hosts);
            if (hosts.Contains(nickname.Text, StringComparer.Ordinal)) consoles.SelectedItem = nickname.Text;
            else if (hosts.Length == 1) consoles.SelectedIndex = 0;
            Note(hosts.Length == 0 ? "No registered consoles reported. Open Chiaki-ng to register your console." :
                $"{hosts.Length} registered consoles. Enter the selected console’s address for Quick Connect.");
        });
        Button("Add registered console to library", async token =>
        {
            var client = RequireClient();
            var details = Details();
            var names = await PlayStationBackend.RegisteredAsync(client, details.Profile, token);
            if (!CurrentQuery(client, details, token)) return;
            if (!names.Contains(details.Nickname, StringComparer.Ordinal))
                throw new ArgumentException("Choose a console already registered in this Chiaki-ng profile.");
            var library = new Library.GameLibrary();
            var game = details.ToLibraryGame();
            if (library.Import([game]).Count == 0) { Note("This console is already in the library."); return; }
            library.Save(game.Path, library.Get(game.Path) with { Platform = "PlayStation Remote Play" });
            Note("Console added to the library. Add artwork or mark it as a favorite from Game details.");
        });
        Button("Discover, wake, or register in Chiaki-ng", async token =>
            await RunClient(RequireClient(), ["--exit-app-on-stream-exit"], false, token));
        Button("Stream settings in WinXotic", _ =>
        {
            string client = RequireClient();
            if (!PlayStationBackend.IsManaged(client)) throw new IOException("Use the verified managed v1.10.1 backend for WinXotic profile editing.");
            using var page = new PlayStationSettingsPage(profile.Text.Trim());
            ScreenNavigation.Show(this, page);
            return Task.CompletedTask;
        });
        Button("Advanced video, audio and controller settings", async token =>
            await RunClient(RequireClient(), [], false, token));
        var power = new ControllerComboBox { BindingContext = new BindingContext(), DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "WinXotic streaming power profile" };
        var profiles = Modes.GetDictonary().Prepend(new KeyValuePair<int, string>(-1, "Keep current power profile")).ToArray();
        power.DisplayMember = "Value";
        power.ValueMember = "Key";
        power.DataSource = profiles;
        var configuredPower = AppConfig.Get("exotic_ps_performance_profile", -1);
        power.SelectedValue = profiles.Any(item => item.Key == configuredPower) ? configuredPower : -1;
        power.SelectionChangeCommitted += (_, _) =>
        {
            if (power.SelectedValue is not int mode) return;
            try
            {
                AppConfig.CommitStrings(new Dictionary<string,string>
                {
                    ["exotic_ps_performance_profile"] = mode.ToString(System.Globalization.CultureInfo.InvariantCulture)
                });
                configuredPower = mode;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                power.SelectedValue = profiles.Any(item => item.Key == configuredPower) ? configuredPower : -1;
                Note("Power profile was not saved. The previous selection remains active.");
            }
        };
        Field(power);
        void Preference(string key, string name, string caption, Func<bool> read)
        {
            var button = new RButton { Height = 35, AccessibleName = name, Font = CosmicTypography.Command };
            void ShowState()
            {
                button.Activated = read();
                button.AccessibleDescription = button.Activated ? "On" : "Off";
                button.Text = caption + " \u00b7 " + button.AccessibleDescription;
            }
            button.Click += (_, _) =>
            {
                try
                {
                    AppConfig.CommitStrings(new Dictionary<string,string> { [key] = read() ? "0" : "1" });
                    ShowState();
                    Note($"{caption} saved. Applies to the next Quick Connect session.");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    ShowState();
                    Note($"{caption} was not saved. The previous selection remains active.");
                }
            };
            ShowState();
            Add(button);
        }
        Preference("exotic_ps_auto_performance", "Auto PlayStation Performance", "Auto PlayStation Performance",
            () => AppConfig.Is("exotic_ps_auto_performance"));
        Preference("exotic_ps_match_refresh", "Temporarily use 60 Hz for Quick Connect", "Temporarily use 60 Hz",
            () => AppConfig.Is("exotic_ps_match_refresh"));
        void SetClient(string client)
        {
            bool changed = !string.Equals(client, PlayStationBackend.Find(), StringComparison.OrdinalIgnoreCase);
            AppConfig.CommitStrings(new Dictionary<string,string> { ["exotic_ps_client"] = client });
            if (!changed) return;
            consoles.Items.Clear();
            drafts.Clear();
            address.Clear();
        }
        Button("Use an existing Windows client", _ =>
        {
            using var picker = new OpenFileDialog { Filter = "Chiaki-ng (chiaki.exe;chiaki-ng.exe)|chiaki.exe;chiaki-ng.exe", CheckFileExists = true };
            if (ScreenNavigation.Pick(this, picker) == DialogResult.OK && PlayStationBackend.IsClient(picker.FileName))
                SetClient(picker.FileName);
            Note(BackendStatus());
            return Task.CompletedTask;
        });
        Button("Install official portable Chiaki-ng", async token =>
        {
            if (ScreenNavigation.Message(this, $"Download and verify Chiaki-ng v{PlayStationBackend.Version} from its official GitHub release?"
                + Environment.NewLine + "The optional Windows x64 package is about 119 MB.", "Install Chiaki-ng",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Note("Downloading and verifying the official Windows x64 backend…");
            string path = await PlayStationBackend.InstallAsync(token);
            if (!IsDisposed && !token.IsCancellationRequested) SetClient(path);
            Note(BackendStatus());
        });
        Button("Check official backend updates", async token => Note(await PlayStationBackend.CheckStableReleaseAsync(token)));
        Button("Chiaki-ng documentation and releases", _ =>
        {
            Process.Start(new ProcessStartInfo(PlayStationBackend.Release) { UseShellExecute = true })?.Dispose();
            return Task.CompletedTask;
        });
        Note(BackendStatus());
        Disposed += (_, _) => { life.Cancel(); life.Dispose(); };
    }

    private void Add(Control control)
    {
        control.Width = Math.Max(260, rows.ClientSize.Width - 45);
        rows.Controls.Add(control);
    }

    private void Button(string label, Func<CancellationToken, Task> action)
    {
        var button = new RButton { Text = label, AccessibleName = label, Height = 35, Font = CosmicTypography.Command };
        button.Click += async (_, _) =>
        {
            if (busy) return;
            var token = life.Token;
            busy = true;
            try { await action(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is Win32Exception or IOException or HttpRequestException or InvalidOperationException
                or ArgumentException or InvalidDataException or TimeoutException or UnauthorizedAccessException or System.Text.Json.JsonException or OperationCanceledException)
            { Note(ex is OperationCanceledException ? "The backend request timed out." : ex.Message); }
            finally { busy = false; }
        };
        Add(button);
    }

    private string RequireClient() => PlayStationBackend.Find() ??
        throw new IOException("Install the official Windows package or select your existing Chiaki-ng installation.");

    private static string BackendStatus()
    {
        var path = PlayStationBackend.Find();
        if (path == null) return "No Chiaki-ng client selected. Install the official portable backend or choose your existing copy.";
        if (PlayStationBackend.IsManaged(path)) return "Managed Chiaki-ng " + PlayStationBackend.Version + " · Windows x64";
        var version = FileVersionInfo.GetVersionInfo(path).ProductVersion;
        return string.IsNullOrWhiteSpace(version) ? "Chiaki-ng is available. Its version appears in the upstream client." :
            "Chiaki-ng backend · " + version;
    }

    internal static bool Remember(PlayStationConsole details)
    {
        try
        {
            AppConfig.CommitStrings(new Dictionary<string,string>
            {
                ["exotic_ps_nickname"] = details.Nickname,
                ["exotic_ps_address"] = details.Address,
                ["exotic_ps_profile"] = details.Profile,
                ["exotic_ps_presentation"] = details.Presentation.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task RunClient(string client, string[] args, bool stream, CancellationToken token, PlayStationConsole? details = null)
    {
        if (BackgroundActivity.Streaming) throw new InvalidOperationException("Disconnect the current stream first.");
        using var refresh = new PlayStationDeviceLease(stream);
        try
        {
            bool reconnect, saved = true, first = true;
            do
            {
                reconnect = false;
                using var child = PlayStationBackend.Start(client, args);
                if (stream)
                    BackgroundActivity.BeginStream(child, playStation: true, profile: details?.Profile, onReconnect: () =>
                    {
                        if (child.HasExited || !child.CloseMainWindow()) return false;
                        reconnect = true;
                        return true;
                    });
                try
                {
                    if (first && details != null) saved = Remember(details);
                    first = false;
                    hud.Hide();
                    await child.WaitForExitAsync();
                    string result = child.ExitCode == 0 ? "Returned from Chiaki-ng." :
                        $"Chiaki-ng exited with code {child.ExitCode}. Check registration and network settings.";
                    Note(saved ? result : "Previous console settings retained. " + result);
                }
                finally { if (stream) BackgroundActivity.EndStream(child); }
            }
            while (reconnect && !token.IsCancellationRequested && !hud.IsDisposed);
        }
        finally
        {
            refresh.Dispose();
            if (!hud.IsDisposed && !token.IsCancellationRequested)
            {
                hud.Show();
                hud.ShowAll();
            }
        }
    }

    private void Note(string message) { if (!IsDisposed && !Disposing) status.Text = message; }
}
