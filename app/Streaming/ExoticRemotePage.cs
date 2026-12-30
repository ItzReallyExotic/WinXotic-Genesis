using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using GHelper.UI;
using GHelper.Display;

namespace GHelper.Streaming;

internal enum RemoteSection { Overview, Hosts, Games, Video, AudioInput, Network, Setup, Cloud }

internal sealed class ExoticRemotePage : RForm
{
    private readonly SettingsForm hud;
    private readonly CancellationTokenSource lifetime = new();
    private readonly FlowLayoutPanel body = new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoScroll = true, Padding = new Padding(13, 10, 13, 10)
    };
    private readonly Label status = new GHelper.UI.CosmicLabel()
    {
        Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(12, 5, 12, 2),
        ForeColor = Color.FromArgb(224, 232, 246), AutoEllipsis = true, AccessibleName = "Exotic Remote status"
    };
    private readonly RComboBox host = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Streaming PC" };
    private readonly List<RemoteHost> hosts = [.. RemoteSettings.Hosts()];
    private RemoteHost[] persistedHosts;
    private bool busy;
    private Process? session;

    internal ExoticRemotePage(SettingsForm hud, RemoteSection section)
    {
        this.hud = hud;
        persistedHosts = hosts.ToArray();
        Text = "Exotic Remote · " + (section switch
        {
            RemoteSection.Hosts => "Connected PCs", RemoteSection.Games => "Remote games",
            RemoteSection.Video => "Stream quality and video", RemoteSection.AudioInput => "Audio and input",
            RemoteSection.Cloud => "Cloud gaming", RemoteSection.Network => "Network diagnostics", RemoteSection.Setup => "Host and client setup", _ => "Overview"
        });
        ClientSize = new Size(520, 565);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        HiddenScrollbars.Attach(body);
        Controls.Add(body);
        Controls.Add(status);
        body.Resize += (_, _) => FitRows();
        switch (section)
        {
            case RemoteSection.Overview: Overview(); break;
            case RemoteSection.Hosts:
                RemoteSettings.Hosts(out bool editable);
                if (editable) Hosts();
                else Paragraph(RemoteSettings.RepairNotice, 90);
                break;
            case RemoteSection.Games: Games(); break;
            case RemoteSection.Video: Video(); break;
            case RemoteSection.AudioInput: AudioInput(); break;
            case RemoteSection.Network: Network(); break;
            case RemoteSection.Setup: Setup(); break;
            case RemoteSection.Cloud: Cloud(); break;
        }
        FitRows();
        if (section is RemoteSection.AudioInput or RemoteSection.Video)
            Note(RemoteSettings.ActiveProfile() is { } pc ? $"Editing settings for {pc.Name}." : "Editing shared PC settings.");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !lifetime.IsCancellationRequested) { lifetime.Cancel(); lifetime.Dispose(); }
        base.Dispose(disposing);
    }

    private void FitRows()
    {
        int width = Math.Max(180, body.ClientSize.Width - body.Padding.Horizontal);
        body.SuspendLayout();
        foreach (Control control in body.Controls) control.Width = width;
        body.ResumeLayout();
    }

    private RButton Button(string text, Action action)
    {
        var control = new RButton { Text = text, Height = 35, Font = CosmicTypography.Command,
            HudAppearance = new HudButtonAppearance(HudGlyph.None, Color.FromArgb(23, 29, 43), Color.FromArgb(32, 47, 62),
                Color.FromArgb(58, 72, 90), Color.White, Color.Silver, CosmicAccent, false, true) };
        control.Click += (_, _) => action();
        body.Controls.Add(control);
        return control;
    }

    private void AsyncButton(string text, Func<CancellationToken, Task> operation) => Button(text, async () =>
    {
        if (busy) return;
        var cancellation = lifetime.Token;
        busy = true;
        try { await operation(cancellation); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or SocketException or Win32Exception or InvalidOperationException or
            HttpRequestException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or InvalidDataException or FormatException)
        {
            WinXoticHealth.Failure("Streaming", ex);
            Note(ex is OperationCanceledException ? "Request timed out. Check connectivity before retrying." : ex.Message);
        }
        finally { busy = false; }
    });

    private void Note(string text) { if (!IsDisposed && !Disposing) status.Text = text; }

    private void Paragraph(string text, int height = 56) => body.Controls.Add(new GHelper.UI.CosmicLabel
    {
        Text = text, Height = height, Padding = new Padding(6, 1, 4, 1), AutoEllipsis = true,
        ForeColor = Color.FromArgb(220, 230, 246)
    });

    private void Row(string label, Control field, int height = 36)
    {
        var row = new TableLayoutPanel { Height = height, ColumnCount = 2, RowCount = 1 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        row.Controls.Add(new GHelper.UI.CosmicLabel { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true }, 0, 0);
        field.Dock = DockStyle.Fill;
        field.AccessibleName = label;
        row.Controls.Add(field, 1, 0);
        body.Controls.Add(row);
    }

    private RComboBox Choice(string label, string[] options, string selected)
    {
        var combo = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(options);
        combo.SelectedIndex = Math.Max(0, Array.IndexOf(options, selected));
        Row(label, combo);
        return combo;
    }

    private CheckBox Toggle(string label, bool selected)
    {
        var box = new CheckBox { Checked = selected };
        Row(label, box);
        return box;
    }

    private NumericUpDown Number(string label, int min, int max, int value)
    {
        var number = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max) };
        Row(label, number);
        return number;
    }

    private void Cloud()
    {
        Paragraph("These shortcuts open the provider in your browser. Sign in there with an existing account. Access depends on your region, games and subscription.", 86);
        foreach (var provider in CloudProvider.Available)
        {
            Button(provider.Name, () =>
            {
                if (ScreenNavigation.Message(this, $"Open {provider.Url.Host} in the browser? WinXotic does not start a subscription.",
                    provider.Name, MessageBoxButtons.YesNo) == DialogResult.Yes) OpenUrl(provider.Url.AbsoluteUri);
            });
        }
        Note("Account status and gameplay remain in the provider's browser session.");
    }

    private void Overview()
    {
        Paragraph("Stream a PC game or desktop with Moonlight and Sunshine. Host pairing takes place in Moonlight and requires approval on the gaming PC.", 66);
        Button("Stream from another PC", () => hud.OpenRemoteSection(this, RemoteSection.Hosts));
        Button("Enable this PC as a host", () => hud.OpenRemoteSection(this, RemoteSection.Setup));
        Button("Open remote games", () => hud.OpenRemoteSection(this, RemoteSection.Games));
        var client = StreamingBackend.FindMoonlight();
        Note(client == null ? "Moonlight is not detected. Host and client setup can install a verified portable copy."
            : $"Moonlight detected · {StreamingBackend.VersionOf(client)}");
    }

    private RemoteHost? Chosen => host.SelectedItem is HostEntry entry ? entry.Host : null;
    private sealed record HostEntry(RemoteHost Host)
    {
        public override string ToString() => $"{Host.Name}  ·  {Host.Address}";
    }

    private bool refreshingHost;
    private void SelectHost(string? address = null)
    {
        address ??= AppConfig.GetString("exotic_remote_last_host", "");
        refreshingHost = true;
        try
        {
            host.Items.Clear();
            host.Items.AddRange(hosts.Select(item => new HostEntry(item)).Cast<object>().ToArray());
            host.SelectedIndex = hosts.Count == 0 ? -1 : Math.Max(0,
                hosts.FindIndex(item => item.Address.Equals(address, StringComparison.OrdinalIgnoreCase)));
        }
        finally { refreshingHost = false; }
    }

    private void HostPicker()
    {
        Row("Streaming PC", host);
        SelectHost();
        host.SelectedIndexChanged += (_, _) =>
        {
            if (!refreshingHost && Chosen is { } selected) AppConfig.Set("exotic_remote_last_host", selected.Address);
        };
    }

    private bool RequireHost(out RemoteHost selected)
    {
        selected = Chosen!;
        if (selected != null) return true;
        Note("Add or select a PC under Connected PCs.");
        return false;
    }

    private bool RequireClient(out string path)
    {
        path = StreamingBackend.FindMoonlight()!;
        if (path != null) return true;
        Note("Moonlight was not found. Open Host and client setup.");
        return false;
    }

    private bool CommitHosts(string? address)
    {
        address ??= hosts.FirstOrDefault()?.Address ?? "";
        if (RemoteSettings.SaveHosts(hosts, persistedHosts, address))
        {
            persistedHosts = hosts.ToArray();
            SelectHost(address);
            return true;
        }
        // A rejected edit must not leak into the next successful save from this page.
        hosts.Clear();
        persistedHosts = RemoteSettings.Hosts();
        hosts.AddRange(persistedHosts);
        SelectHost();
        Note(RemoteSettings.SaveNotice);
        return false;
    }

    private void Hosts()
    {
        HostPicker();
        var displayName = new TextBox { PlaceholderText = "Gaming PC", MaxLength = 48 };
        var address = new TextBox { PlaceholderText = "PC name, LAN IP or VPN IP", MaxLength = 253 };
        Row("Friendly name", displayName);
        Row("Hostname or IP", address);
        Paragraph("Use a private LAN or VPN address. A hostname must resolve only to private addresses. Pairing remains in Moonlight.", 64);
        Button("Save PC", () =>
        {
            if (!PrivateEndpoint.TryHost(address.Text, out var target))
            {
                Note("Enter a hostname or an IPv4/IPv6 address without a URL, path, or port.");
                return;
            }
            if (System.Net.IPAddress.TryParse(target, out _))
            {
                try { target = PrivateEndpoint.Require(target); }
                catch (InvalidOperationException ex) { Note(ex.Message); return; }
            }
            string name = string.IsNullOrWhiteSpace(displayName.Text) ? target : displayName.Text.Trim();
            int old = hosts.FindIndex(item => item.Address.Equals(target, StringComparison.OrdinalIgnoreCase));
            if (old >= 0) hosts[old] = hosts[old] with { Name = name };
            else if (hosts.Count < 40) hosts.Add(new RemoteHost(name, target));
            else { Note("Remove a saved PC before adding another."); return; }
            if (!CommitHosts(target)) return;
            Note("PC saved. Choose Pair with Moonlight to authorize streaming.");
        });
        AsyncButton("Update selected PC address", async token =>
        {
            if (!RequireHost(out var selected)) return;
            string next = await PrivateEndpoint.ResolveAsync(address.Text, token);
            if (token.IsCancellationRequested || Chosen != selected) return;
            if (hosts.Any(pc => pc != selected && pc.Address.Equals(next, StringComparison.OrdinalIgnoreCase)))
            {
                Note("Another PC already uses that address.");
                return;
            }
            if (ScreenNavigation.Message(this,
                $"Confirm {selected.Name} moved to {next}. Keep this PC's saved profile and wake settings?",
                "Update private address", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            int index = hosts.IndexOf(selected);
            if (index < 0 || token.IsCancellationRequested || Chosen != selected) return;
            hosts[index] = selected with { Address = next };
            if (!CommitHosts(next)) return;
            Note("Address updated. Refresh the catalog. Update the Moonlight profile if pairing changed.");
        });
        var profile = Button("PC profile", () =>
        {
            if (!RequireHost(out var selected)) return;
            int index = hosts.IndexOf(selected);
            if (index < 0) return;
            var pc = selected with { UseProfile = !selected.UseProfile, Profile = selected.Profile ?? RemoteSettings.Shared() };
            hosts[index] = pc;
            if (!CommitHosts(pc.Address)) return;
            Note(pc.UseProfile ? "Video and audio edits now apply only to this PC." : "Shared settings active. Your dedicated profile is retained.");
        });
        void UpdateProfile() => profile.Text = Chosen?.UseProfile == true ? "Use shared PC settings" : "Use a dedicated PC profile";
        host.SelectedIndexChanged += (_, _) => UpdateProfile();
        UpdateProfile();
        Button("Use existing Moonlight PCs", () =>
        {
            if (!RequireClient(out string client)) return;
            var existing = StreamingBackend.ExistingMoonlightHosts(client);
            if (existing.Length == 0)
            {
                Note("No saved PCs were found in the installed Moonlight profile. Use discovery or enter the PC manually.");
                return;
            }

            int updated = 0;
            string? first = null;
            string? previous = Chosen?.Address;
            Guid? currentId = Chosen?.MoonlightId;
            foreach (var entry in existing)
            {
                if (MoonlightTarget.HasConflict(entry, existing)) continue;
                if (System.Net.IPAddress.TryParse(entry.Address, out _))
                {
                    try { PrivateEndpoint.Require(entry.Address); }
                    catch (InvalidOperationException) { continue; }
                }
                if (!MoonlightTarget.Merge(hosts, entry)) continue;
                first ??= entry.Address;
                if (entry.MoonlightId == currentId) previous = entry.Address;
                updated++;
            }
            if (updated != 0)
            {
                if (!CommitHosts(previous ?? first)) return;
            }
            Note($"{updated} PCs synchronized. {existing.Length - updated} skipped. Check address conflicts or non-private hosts.");
        });
        AsyncButton("Discover nearby PCs", async cancellation =>
        {
            Note("Looking for compatible PCs on the local network…");
            var found = await StreamingDiscovery.ScanAsync(cancellation);
            if (IsDisposed) return;
            if (found.Length == 0)
            {
                Note("No local announcements received. Enter the PC hostname or IP manually.");
                return;
            }
            PickDiscovered(found, address, displayName);
        });
        AsyncButton("Pair with Moonlight", async token =>
        {
            if (!RequireHost(out var selected) || !RequireClient(out string client)) return;
            if (ScreenNavigation.Message(this,
                "Moonlight will show a PIN. On the gaming PC, open Sunshine’s PIN page and approve this device.",
                "Authorize this device", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            try
            {
                var endpoint = await PrivateEndpoint.ResolveAsync(selected.Address, token);
                if (Chosen != selected || token.IsCancellationRequested) return;
                using var process = StreamingBackend.StartPairing(client, endpoint);
                Note("Complete the PIN approval in Moonlight and Sunshine, then refresh the Streaming catalog.");
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException) { Note(ex.Message); }
        });
        Button("Configure host wake", () =>
        {
            if (!RequireHost(out var selected)) return;
            using var page = new RForm { Text = "Host wake", ClientSize = new Size(450, 420) };
            var form = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Padding = new Padding(10), AutoScroll = true };
            HiddenScrollbars.Attach(form);
            var mac = new TextBox { Text = selected.WakeMac ?? "", PlaceholderText = "Wired adapter MAC address",
                AccessibleName = "Wired adapter MAC address", Width = 405, MaxLength = 24 };
            var automatic = new CheckBox { Text = "Wake automatically before streaming", Checked = selected.AutoWake, AutoSize = true };
            var seconds = new NumericUpDown { Minimum = 10, Maximum = 120, Value = Math.Clamp(selected.WakeSeconds, 10, 120),
                AccessibleName = "Wake timeout in seconds" };
            var attempts = new NumericUpDown { Minimum = 1, Maximum = 5, Value = Math.Clamp(selected.WakeAttempts, 1, 5),
                AccessibleName = "Wake packet attempts" };
            var info = new GHelper.UI.CosmicLabel { Width = 405, Height = 86, Text =
                "Wake uses a local IPv4 broadcast. Enable Wake-on-LAN on the gaming PC’s wired adapter and in its firmware. A routed VPN typically needs a separate LAN relay." };
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var detect = new RButton { Text = "Detect MAC address from this LAN", Width = 405, Height = 38 };
            detect.Click += async (_, _) =>
            {
                detect.Enabled = false;
                try
                {
                    var endpoint = await PrivateEndpoint.ResolveAsync(selected.Address, operation.Token);
                    var result = await WakeOnLan.DiscoverMacAsync(endpoint, operation.Token);
                    if (!page.IsDisposed) mac.Text = result;
                }
                catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
                catch (Exception ex) when (ex is IOException or SocketException or FormatException or InvalidOperationException or TimeoutException)
                { if (!page.IsDisposed) info.Text = ex.Message; }
                finally { if (!detect.IsDisposed) detect.Enabled = true; }
            };
            var save = new RButton { Text = "Save wake settings", Width = 405, Height = 38 };
            save.Click += (_, _) =>
            {
                string value = mac.Text.Trim();
                if (automatic.Checked || value.Length != 0)
                {
                    try { _ = WakeOnLan.MagicPacket(value); }
                    catch (FormatException ex) { info.Text = ex.Message; return; }
                }
                int index = hosts.IndexOf(selected);
                if (index < 0) return;
                hosts[index] = selected with { WakeMac = value, AutoWake = automatic.Checked, WakeSeconds = (int)seconds.Value, WakeAttempts = (int)attempts.Value };
                if (!CommitHosts(selected.Address)) { info.Text = RemoteSettings.SaveNotice; return; }
                page.DialogResult = DialogResult.OK;
            };
            form.Controls.AddRange([mac, automatic, new GHelper.UI.CosmicLabel { Text = "Timeout in seconds", AutoSize = true }, seconds,
                new GHelper.UI.CosmicLabel { Text = "Packet attempts", AutoSize = true }, attempts, detect, save, info]);
            page.Controls.Add(form);
            ScreenNavigation.Show(this, page);
            operation.Cancel();
        });
        AsyncButton("Wake PC", async token =>
        {
            if (!RequireHost(out var selected)) return;
            if (string.IsNullOrWhiteSpace(selected.WakeMac)) { Note("Configure the PC’s MAC address first."); return; }
            Note("Waiting for Sunshine to respond…");
            var endpoint = await PrivateEndpoint.ResolveAsync(selected.Address, token);
            if (Chosen != selected || token.IsCancellationRequested) return;
            Note(await WakeOnLan.WakeAsync(selected with { Address = endpoint }, token) ? "Sunshine responded. Refresh the Streaming catalog to verify access."
                : "Sunshine did not respond before the wake timeout.");
        });
        Button("Remove saved PC", () =>
        {
            if (!RequireHost(out var selected)) return;
            if (ScreenNavigation.Message(this, $"Remove {selected.Name} from Exotic Remote? Revoke device access on the host in Sunshine.",
                "Remove PC", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            hosts.Remove(selected);
            if (!CommitHosts(null)) return;
            Note("PC removed from WinXotic.");
        });
        Paragraph("Saved PCs are shortcuts. Sunshine controls access and lets you revoke paired devices on the host.", 45);
    }

    private void PickDiscovered(RemoteHost[] found, TextBox address, TextBox displayName)
    {
        using var page = new RForm { Text = "Discovered PCs", ClientSize = new Size(440, 340) };
        var list = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Discovered PCs" };
        list.Items.AddRange(found.Select(item => new HostEntry(item)).Cast<object>().ToArray());
        list.SelectedIndex = 0;
        var use = new RButton { Text = "Use selected PC", Dock = DockStyle.Bottom, Height = 40, DialogResult = DialogResult.OK };
        page.Controls.Add(list);
        page.Controls.Add(use);
        page.AcceptButton = use;
        if (ScreenNavigation.Show(this, page) != DialogResult.OK || list.SelectedItem is not HostEntry entry) return;
        address.Text = entry.Host.Address;
        displayName.Text = entry.Host.Name[..Math.Min(48, entry.Host.Name.Length)];
        Note("Select Save PC to remember this address. Discovery does not authorize the host.");
    }

    private Action? returnToStreaming;
    internal Panel EmbedLauncher(Action restore, int height)
    {
        returnToStreaming = restore;
        var panel = new Panel { Dock = DockStyle.Top, Height = height };
        var list = body.Controls.OfType<StreamBackdrop>().Single();
        var buttons = body.Controls.OfType<RButton>().ToArray();
        var picker = body.Controls.OfType<TableLayoutPanel>().Single();
        var actions = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Bottom, Height = height / 7 };
        string[] names = ["Start stream", "Live preview", "Disconnect"];
        for (int i = 0; i < names.Length; i++)
        {
            var action = buttons[i+1];
            action.AccessibleName = action.Text;
            action.Text = names[i];
            action.Dock = DockStyle.Fill;
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / names.Length));
            actions.Controls.Add(action, i, 0);
        }
        picker.Dock = buttons[0].Dock = DockStyle.Top;
        picker.Height = buttons[0].Height = height / 8;
        IButtonControl? previous = null;
        list.Enter += (_, _) => { previous = hud.AcceptButton; hud.AcceptButton = buttons[1]; };
        list.Leave += (_, _) => { if (hud.AcceptButton == buttons[1]) hud.AcceptButton = previous; };
        list.Dock = DockStyle.Fill;
        status.Height = height / 7;
        status.Padding = new Padding(4);
        panel.Controls.AddRange([list, actions, status, buttons[0], picker]);
        void Reload()
        {
            if (!panel.Visible || busy) return;
            var saved = RemoteSettings.Hosts();
            var address = AppConfig.GetString("exotic_remote_last_host", "");
            if (hosts.SequenceEqual(saved) && (string.IsNullOrEmpty(address) || Chosen?.Address == address)) return;
            hosts.Clear();
            hosts.AddRange(saved);
            SelectHost();
        }
        panel.VisibleChanged += (_, _) => Reload();
        panel.Enter += (_, _) => Reload();
        Note(hosts.Count == 0 ? "Add a PC under PC hosts and profiles." : "Refresh the catalog to choose a game or desktop.");
        return panel;
    }

    private void Games()
    {
        HostPicker();
        var backdrop = new StreamBackdrop { Height = 215, AccessibleName = "Remote games and live stream" };
        RemoteHost? catalogHost = null;
        MoonlightTarget? catalogTarget = null;
        static MoonlightTarget Target(string client, RemoteHost pc, string endpoint) =>
            MoonlightTarget.Select(pc, endpoint, pc.MoonlightId.HasValue ? StreamingBackend.ExistingMoonlightHosts(client) : []);
        Button("Refresh host catalog", async () =>
        {
            if (busy || !RequireHost(out var selected) || !RequireClient(out string client)) return;
            var cancellation = lifetime.Token;
            busy = true;
            backdrop.Items.Clear();
            catalogHost = null;
            Note("Requesting the authorized application list from Moonlight…");
            try
            {
                var endpoint = await PrivateEndpoint.ResolveAsync(selected.Address, cancellation);
                if (Chosen != selected || !await WakeIfNeeded(selected with { Address = endpoint }, cancellation)) return;
                if (Chosen != selected || cancellation.IsCancellationRequested) return;
                var target = Target(client, selected, endpoint);
                var apps = await StreamingBackend.ListAppsAsync(client, target, cancellation);
                if (IsDisposed || Chosen != selected) return;
                backdrop.Items.AddRange(apps);
                if (apps.Length > 0) backdrop.SelectedIndex = 0;
                backdrop.Invalidate();
                catalogHost = selected;
                catalogTarget = target;
                WinXoticHealth.Report("Moonlight catalog", "Healthy", "Authorized application list returned.");
                if (apps.Length > 0 && backdrop.Parent is { ContainsFocus: true } container) ControllerNavigation.RestoreFocus(container, backdrop);
                Note($"{apps.Length} published apps from {selected.Name}.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or TimeoutException or SocketException or FormatException)
            {
                WinXoticHealth.Failure("Moonlight catalog", ex);
                Note(ex.Message);
            }
            finally { busy = false; }
        });
        host.SelectedIndexChanged += (_, _) => { catalogHost = null; backdrop.Items.Clear(); };
        body.Controls.Add(backdrop);
        async Task Start(bool preview)
        {
            if (busy || !RequireHost(out var selected) || !RequireClient(out string client)) return;
            if (catalogHost != selected || backdrop.SelectedItem is not string app)
            {
                Note("Refresh this PC’s catalog and select a game or Desktop first.");
                return;
            }
            var cancellation = lifetime.Token;
            busy = true;
            bool hidden = false, changedRefresh = false;
            var before = default(DisplayNative.DEVMODE);
            string? display = null;
            var request = selected.Effective(RemoteSettings.Shared());
            if (preview) request = request with { Display = "windowed", MatchRefresh = false, Statistics = false };
            try
            {
                var endpoint = await PrivateEndpoint.ResolveAsync(selected.Address, cancellation);
                var target = Target(client, selected, endpoint);
                if (target != catalogTarget || catalogHost != selected || Chosen != selected)
                {
                    Note("The PC address or selection changed. Refresh the host catalog first.");
                    return;
                }
                if (!await WakeIfNeeded(selected with { Address = endpoint }, cancellation)) return;
                if (catalogHost != selected || Chosen != selected || backdrop.SelectedItem as string != app) return;
                cancellation.ThrowIfCancellationRequested();
                if (BackgroundActivity.Streaming) throw new InvalidOperationException("Disconnect the current stream first.");
                if (request.MatchRefresh && !ScreenNative.IsExternalDisplayConnected())
                {
                    display = ScreenNative.FindLaptopScreen();
                    if (display != null) changedRefresh = CosmicDisplayModes.TryPreviewRefresh(display, request.Fps, out before);
                }
                var measurements = new StreamMeasurements();
                using var process = StreamingBackend.StartStream(client, target, app, request, measurements);
                session = process;
                BackgroundActivity.BeginStream(process);

                hud.Hide();
                hidden = true;
                var exit = process.WaitForExitAsync();
                if (preview)
                {
                    for (int tick = 0; tick < 100 && !exit.IsCompleted && !cancellation.IsCancellationRequested; tick++)
                    {
                        process.Refresh();
                        if (process.MainWindowHandle != 0 && process.MainWindowTitle.EndsWith(" - Moonlight", StringComparison.Ordinal))
                        {
                            hud.Show();
                            hud.ShowAll();
                            returnToStreaming?.Invoke();
                            hud.Activate();
                            hidden = false;
                            backdrop.Follow(process.MainWindowHandle);
                            Note("Live stream preview. Switch to Moonlight to play.");
                            break;
                        }
                        await Task.WhenAny(exit, Task.Delay(150));
                    }
                }
                await exit;
                BackgroundActivity.EndStream(process);

                var report = measurements.Report(selected.Address, request) with { PairedId = selected.MoonlightId };
                if (report.Rendered != null) RemoteSettings.SaveReport(report);
                Note(process.ExitCode == 0 ? "Moonlight closed. Your game selection was preserved."
                    : $"Moonlight closed with exit code {process.ExitCode}. Review the host and Moonlight settings before retrying.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or SocketException or FormatException or TimeoutException)
            {
                WinXoticHealth.Failure("Streaming", ex);
                Note(ex.Message);
            }
            finally
            {
                if (!backdrop.IsDisposed) backdrop.Stop();
                if (session is { } ended) BackgroundActivity.EndStream(ended);
                session = null;
                if (changedRefresh && display != null && CosmicDisplayModes.IsCurrentMode(display, before, request.Fps))
                    CosmicDisplayModes.RestoreResolution(display, before);
                busy = false;
                if (hidden && !hud.IsDisposed && !cancellation.IsCancellationRequested)
                {
                    hud.Show();
                    hud.ShowAll();
                    returnToStreaming?.Invoke();
                    if (backdrop.Parent is { } container) ControllerNavigation.RestoreFocus(container, backdrop);
                }
            }
        }
        AcceptButton = Button("Start selected stream", async () => await Start(false));
        backdrop.DoubleClick += async (_, _) => await Start(false);
        Button("Start with live HUD preview", async () => await Start(true));
        Button("Disconnect this stream", () =>
        {
            if (session is not { HasExited: false } running)
            {
                Note("Exotic Remote has no active Moonlight process.");
                return;
            }
            if (!running.CloseMainWindow()) Note("Use Moonlight’s disconnect shortcut Ctrl+Alt+Shift+Q.");
        });
        Paragraph("Moonlight renders the stream in its own window. Closing the stream leaves the remote game running.", 44);
    }

    private async Task<bool> WakeIfNeeded(RemoteHost selected, CancellationToken token)
    {
        if (!selected.AutoWake) return true;
        Note("Checking the selected PC and waking it if needed…");
        if (await WakeOnLan.WakeAsync(selected, token)) return true;
        Note("Sunshine did not respond within the wake timeout. Verify the host and local network.");
        return false;
    }
    private void Video()
    {
        var edit = RemoteSettings.Edit();
        StreamOptions options = edit.Settings;
        var preset = Choice("Quality preset", [.. StreamOptions.Presets.Select(item => item.Name), "Custom"], "Custom");
        var width = Number("Width (pixels)", 640, 3840, options.Width);
        var height = Number("Height (pixels)", 360, 2160, options.Height);
        var fps = Number("Requested FPS", 30, 120, options.Fps);
        var bitrate = Number("Requested Mbps", 5, 100, options.Mbps);
        var display = Choice("Presentation", ["borderless", "fullscreen", "windowed"], options.Display);
        var codec = Choice("Video codec", ["auto", "HEVC"], options.Codec);
        var decoder = Choice("Video decoding", ["auto", "hardware"], options.Decoder);
        var refresh = Toggle("Temporarily match panel Hz to FPS", options.MatchRefresh);
        var hostDisplay = Toggle("Request host display optimization", options.RequestHostDisplay);
        var pacing = Toggle("Frame pacing", options.FramePacing);
        var statistics = Toggle("Moonlight statistics overlay", options.Statistics);
        preset.SelectedIndexChanged += (_, _) =>
        {
            if (preset.SelectedIndex < 0 || preset.SelectedIndex >= StreamOptions.Presets.Length) return;
            var choice = StreamOptions.Presets[preset.SelectedIndex];
            (width.Value, height.Value, fps.Value, bitrate.Value) = (choice.Width, choice.Height, choice.Fps, choice.Mbps);
        };
        Button("Match this display", () =>
        {
            var displaySize = Screen.FromControl(hud).Bounds.Size;
            width.Value = Math.Clamp(displaySize.Width, 640, 3840);
            height.Value = Math.Clamp(displaySize.Height, 360, 2160);
            preset.SelectedIndex = StreamOptions.Presets.Length;
        });
        Button("Save video settings", () =>
        {
            if (!RemoteSettings.SaveOptions(edit.Settings with
            {
                Width = (int)width.Value, Height = (int)height.Value, Fps = (int)fps.Value, Mbps = (int)bitrate.Value,
                Display = display.SelectedItem?.ToString() ?? "borderless", FramePacing = pacing.Checked, Statistics = statistics.Checked,
                Codec = codec.SelectedItem?.ToString() ?? "auto", Decoder = decoder.SelectedItem?.ToString() ?? "auto",
                MatchRefresh = refresh.Checked, RequestHostDisplay = hostDisplay.Checked
            }, edit)) { Note(RemoteSettings.SaveNotice); return; }
            edit = RemoteSettings.Edit();
            Note("Video settings saved. They apply to the next stream.");
        });
        Button("Sunshine display and virtual monitor setup", () => OpenUrl("https://docs.lizardbyte.dev/projects/sunshine/latest/md_docs_2configuration.html"));
        Paragraph("Host display selection and restoration are controlled by Sunshine. Enable host display optimization only after configuring the target display on the host.", 58);
        Paragraph("HDR is off for these profiles. Use automatic codec and decoding on an untested host. Refresh matching is optional and restores the prior internal-panel mode when streaming ends.", 60);
    }

    private void AudioInput()
    {
        var edit = RemoteSettings.Edit();
        StreamOptions options = edit.Settings;
        var audio = Choice("Audio channels", ["stereo", "5.1-surround", "7.1-surround"], options.Audio);
        var hostAudio = Toggle("Also play audio on host", options.HostAudio);
        var controller = Toggle("Allow multiple controllers", options.MultiController);
        var mouse = Toggle("Absolute desktop mouse", options.AbsoluteMouse);
        var touch = Toggle("Use touchscreen as trackpad", options.Trackpad);
        Button("Save audio and input", () =>
        {
            if (!RemoteSettings.SaveOptions(edit.Settings with
            {
                Audio = audio.SelectedItem?.ToString() ?? "stereo", HostAudio = hostAudio.Checked,
                MultiController = controller.Checked, AbsoluteMouse = mouse.Checked, Trackpad = touch.Checked
            }, edit)) { Note(RemoteSettings.SaveNotice); return; }
            edit = RemoteSettings.Edit();
            Note("Audio and input settings saved for the next stream.");
        });
        Paragraph("Moonlight handles stream input. Gamepad forwarding in the background is disabled when another window takes focus.", 55);
    }

    private void Network()
    {
        HostPicker();
        AsyncButton("Test PC connectivity", async cancellation =>
        {
            if (!RequireHost(out var selected)) return;
            Note($"Testing {selected.Address} on the default Sunshine TCP port…");
            var endpoint = await PrivateEndpoint.ResolveAsync(selected.Address, cancellation);
            if (Chosen != selected || cancellation.IsCancellationRequested) return;
            var ms = await StreamingBackend.ProbeAsync(endpoint, cancellation);
            if (Chosen != selected) return;
            Note(ms == null ? "No TCP response on port 47984. Check the PC, LAN/VPN, and Sunshine firewall settings."
                : $"TCP port 47984 responded in {ms} ms including connection setup.");
        });
        Paragraph("For off-LAN use, enter the PC’s address on your existing private VPN. The test measures TCP setup time. Stream metrics appear in Moonlight’s statistics overlay.", 70);
        Button("Evaluate last stream", () =>
        {
            if (RemoteSettings.ReportFor(Chosen) is not { } result)
            {
                Note("No matching stream measurements are available for this PC.");
                return;
            }
            static string Format(double? value, string unit) => value is double n ? $"{n:0.##} {unit}" : "N/A";
            string metrics = $"Rendered: {Format(result.Rendered, "FPS")}  ·  Incoming: {Format(result.Incoming, "FPS")}" +
                $"{Environment.NewLine}Network: {Format(result.Rtt, "ms")}  ·  Variance: {Format(result.Variance, "ms")}" +
                $"{Environment.NewLine}Decode: {Format(result.DecodeMs, "ms")}  ·  Host processing: {Format(result.HostMs, "ms")}" +
                $"{Environment.NewLine}Network drops: {Format(result.NetworkDrops, "%")}  ·  Jitter drops: {Format(result.JitterDrops, "%")}" +
                $"{Environment.NewLine}Codec: {result.Codec ?? "N/A"}  ·  Decoder: {result.Decoder ?? "N/A"}" +
                $"{Environment.NewLine}{Environment.NewLine}{result.Recommend()}";
            ScreenNavigation.Message(this, metrics, "Last stream measurements");
        });
        Button("Sunshine networking documentation", () => OpenUrl("https://docs.lizardbyte.dev/projects/sunshine/latest/"));
    }

    private void Setup()
    {
        void Status()
        {
            string Format(string? path) => path == null ? "not detected" : StreamingBackend.VersionOf(path);
            Note($"Moonlight · {Format(StreamingBackend.FindMoonlight())}   |   Sunshine · {Format(StreamingBackend.FindSunshine())}");
        }
        Paragraph("Install Moonlight on the handheld and Sunshine on the gaming PC. A detected installation keeps its existing configuration and authorizations.", 63);
        Button("Detect installed software", Status);
        Button("Use an existing Moonlight executable", () =>
        {
            using var file = new OpenFileDialog { Filter = "Moonlight (Moonlight.exe)|Moonlight.exe" };
            if (ScreenNavigation.Pick(this, file) != DialogResult.OK) return;
            if (!StreamingBackend.IsMoonlight(file.FileName)) { Note("Choose an installed Moonlight.exe."); return; }
            AppConfig.Set("exotic_remote_moonlight", file.FileName);
            Status();
        });
        AsyncButton("Install verified Moonlight portable", async cancellation =>
        {
            if (StreamingBackend.FindMoonlight() != null) { Status(); return; }
            if (ScreenNavigation.Message(this, "Install the verified official Moonlight 6.2.0 portable client for this Windows user?",
                "Install Moonlight", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Note("Downloading and verifying the official Moonlight package…");
            await StreamingBackend.InstallMoonlightAsync(cancellation);
            Status();
        });
        AsyncButton("Install Sunshine on this PC", async cancellation =>
        {
            if (StreamingBackend.FindSunshine() != null) { Status(); return; }
            if (ScreenNavigation.Message(this,
                "Install Sunshine only on the gaming PC you want to use as a host. Windows will ask for administrator approval.",
                "Install Sunshine host", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Note("Downloading and verifying the official Sunshine installer…");
            int result = await StreamingBackend.InstallSunshineAsync(cancellation);
            Note(result is 0 or 3010 ? "Sunshine installer completed. Use local host setup to create credentials."
                : $"Windows Installer returned {result}.");
        });
        Button("Open local Sunshine setup", () =>
        {
            if (StreamingBackend.FindSunshine() == null) { Note("Sunshine was not detected on this PC."); return; }
            OpenUrl("https://localhost:47990/");
        });
        Button("Official Sunshine setup guide", () => OpenUrl("https://docs.lizardbyte.dev/projects/sunshine/latest/"));
        Status();
    }

    private void OpenUrl(string url)
    {
        try { using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Win32Exception ex) { Note(ex.Message); }
    }
}
