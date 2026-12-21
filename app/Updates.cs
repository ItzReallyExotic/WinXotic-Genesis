using GHelper.AutoUpdate;
using GHelper.Helpers;
using GHelper.UI;
using Entry = GHelper.UpdatesController.DriverUpdate;

namespace GHelper;

public partial class Updates : RForm
{
    private readonly UpdatesController controller = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<Entry> entries = [];
    private static readonly HashSet<string> running = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AsusPackage> downloads = new(StringComparer.OrdinalIgnoreCase);
    private string model = "", bios = "", active = "";
    private int category, page;
    private bool scanning;
    private bool ClosedPage => IsDisposed || Disposing || lifetime.IsCancellationRequested;
    private int Capacity => Math.Clamp(rows.ClientSize.Height / Math.Max(1, 54 * DeviceDpi / 96), 1, 8);

    public Updates()
    {
        InitializeComponent();
        InitTheme(true);
        Shown += async (_, _) => await Scan();
        refresh.Click += async (_, _) => await Scan();
        serial.Click += async (_, _) =>
        {
            string id = await Task.Run(controller.GetSerialNumber);
            if (!ClosedPage) detail.Text = $"{model}   ·   BIOS {bios}   ·   Serial {id}";
        };
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            tabs[i].Click += (_, _) => { category = index; page = 0; Render(); };
        }
        previous.Click += (_, _) => { page--; Render(); };
        next.Click += (_, _) => { page++; Render(); };
        rows.ClientSizeChanged += (_, _) => { if (Visible && !ClosedPage && !scanning) Render(); };
        Disposed += (_, _) =>
        {
            lifetime.Cancel();
            foreach (var package in downloads.Values) package.Dispose();
            lifetime.Dispose();
        };
    }

    private async Task<List<Entry>?> Feed(bool firmware, CancellationToken token)
    {
        string name = firmware ? "GetPDBIOS" : "GetPDDrivers";
        string id = Uri.EscapeDataString(model);
        string url = $"https://rog.asus.com/support/webapi/product/{name}?website=global&model={id}&cpu={id}" +
            (firmware ? "" : "&osid=52") + (AppConfig.IsROG() ? "&systemCode=rog" : "");
        try
        {
            var items = await controller.FetchUpdates(url, token).ConfigureAwait(false);
            controller.ResolveStatus(items, firmware ? 1 : 0, bios, token, model);
            return items.Where(i => i.status != UpdatesController.STATUS_HIDDEN).ToList();
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) Logger.WriteLine($"ASUS {name} check failed: {ex.GetType().Name}");
            return null;
        }
    }

    private async Task Scan(string note = "")
    {
        if (ClosedPage || scanning || active.Length > 0) return;
        scanning = true;
        refresh.Enabled = false;
        summary.ForeColor = Blue;
        summary.Text = "Checking installed drivers and firmware…";
        detail.Text = note;
        entries.Clear();
        Render();
        var token = lifetime.Token;
        try
        {
            (bios, model) = await Task.Run(AppConfig.GetBiosAndModel, token);
            if (ClosedPage) return;
            if (AppConfig.ContainsModel("NUC")) model = AppConfig.GetModelShort();
            if (string.IsNullOrWhiteSpace(model)) throw new InvalidOperationException("Model unavailable");
            var results = await Task.WhenAll(Feed(true, token), Feed(false, token));
            if (ClosedPage) return;
            foreach (var list in results)
                if (list != null) entries.AddRange(list);
            foreach (string hash in downloads.Keys.ToArray())
                if (!entries.Any(e => e.sha256 == hash && e.status == UpdatesController.STATUS_NEW))
                {
                    downloads[hash].Dispose();
                    downloads.Remove(hash);
                }
            var failed = results[0] == null || results[1] == null || entries.Count == 0;
            summary.Text = failed ? $"{model}   ·   Check incomplete" : $"{model}   ·   Checked {DateTime.Now:t}";
            summary.ForeColor = failed ? Neutral : foreMain;
            string result = failed ? "Some checks are unavailable. Try Check now again." :
                entries.Any(e => e.status == UpdatesController.STATUS_NOT_FOUND)
                ? "Review means the installed and ASUS versions cannot be compared reliably."
                : "Only updates matched to this device are listed.";
            detail.Text = note.Length > 0 ? note + "  " + result : result;
        }
        catch (Exception ex)
        {
            if (!ClosedPage)
            {
                Logger.WriteLine("Device scan failed: " + ex.GetType().Name);
                summary.Text = "Check unavailable";
                summary.ForeColor = Neutral;
                detail.Text = "Could not read the device or catalog. Try Check now again.";
            }
        }
        finally
        {
            scanning = false;
            if (!ClosedPage) { refresh.Enabled = true; Render(); }
        }
    }

    private static string PendingKey(Entry item) => "asus_restart_" + item.sha256;
    private static bool RestartPending(Entry item)
    {
        if (!long.TryParse(AppConfig.GetString(PendingKey(item), ""), out long start)) return false;
        return start >= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Environment.TickCount64;
    }

    private int State(Entry item)
    {
        if (item.status != UpdatesController.STATUS_NEW) return item.status;
        if (active == item.sha256 || running.Contains(item.sha256) || downloads.ContainsKey(item.sha256) || RestartPending(item))
            return 0;
        return UpdatesController.STATUS_NEW;
    }

    private bool rendering;
    private void Render()
    {
        if (rendering || ClosedPage) return;
        rendering = true;
        rows.SuspendLayout();
        try
        {
            for (int i = 0; i < tabs.Length; i++) tabs[i].Activated = i == category;
            var selected = entries.Where(e => category == 0 || e.firmware == (category == 2))
                .OrderBy(e => State(e) switch { 1 => 0, 0 => 1, 2 => 2, _ => 3 }).ThenBy(e => e.title).ToList();
            var legend = new[] { (-1, "Up to date", Green), (0, "Pending", Blue), (1, "Needs update", Red), (2, "Review", Neutral) };
            for (int i = 0; i < legend.Length; i++)
            {
                var (state, text, color) = legend[i];
                counts[i].Text = $"{text}   {(scanning ? "…" : selected.Count(e => State(e) == state).ToString())}";
                counts[i].ForeColor = color;
            }
            int capacity = Capacity;
            int pages = Math.Max(1, (selected.Count + capacity - 1) / capacity);
            page = Math.Clamp(page, 0, pages - 1);
            previous.Enabled = page > 0;
            next.Enabled = page + 1 < pages;
            pageNumber.Text = scanning ? "Checking…" : selected.Count == 0 ? "No matching items" : $"Page {page + 1} of {pages}";
            while (rows.Controls.Count > 0) rows.Controls[0].Dispose();
            rows.RowStyles.Clear();
            rows.RowCount = capacity;
            for (int i = 0; i < capacity; i++) rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / capacity));
            foreach (var item in selected.Skip(page * capacity).Take(capacity))
            {
                int state = State(item);
                rows.Controls.Add(Caption(item.title));
                rows.Controls.Add(Caption(item.installed ?? "Unknown"));
                rows.Controls.Add(Caption(item.version));
                var status = Caption(state switch
                {
                    UpdatesController.STATUS_UPTODATE => "Up to date",
                    UpdatesController.STATUS_NEW => "Needs update",
                    UpdatesController.STATUS_NOT_FOUND => "Review",
                    _ when RestartPending(item) => "Restart pending",
                    _ => "Pending"
                });
                status.ForeColor = state switch
                {
                    UpdatesController.STATUS_UPTODATE => Green,
                    UpdatesController.STATUS_NEW => Red,
                    UpdatesController.STATUS_PENDING => Blue,
                    _ => Neutral
                };
                rows.Controls.Add(status);
                if (state == UpdatesController.STATUS_NEW && AsusPackage.Supported(item) && active.Length == 0)
                {
                    var action = Command("Download");
                    action.ForeColor = Red;
                    action.AccessibleName = $"Needs update. Download {item.title} {item.version} {item.size}";
                    action.Click += async (_, _) => await Download(item);
                    rows.Controls.Add(action);
                }
                else if (downloads.ContainsKey(item.sha256) && active.Length == 0 && running.Count == 0)
                {
                    var install = Command("Run setup");
                    install.ForeColor = Blue;
                    install.AccessibleName = $"Run verified setup for {item.title} {item.version}";
                    install.Click += async (_, _) => await Install(item);
                    rows.Controls.Add(install);
                }
                else
                {
                    var info = Caption(state switch
                    {
                        UpdatesController.STATUS_NEW when !AsusPackage.Supported(item) => "Manual only",
                        UpdatesController.STATUS_PENDING when running.Contains(item.sha256) => "Installing…",
                        UpdatesController.STATUS_PENDING when active == item.sha256 => "Downloading…",
                        _ => item.date
                    });
                    info.ForeColor = Neutral;
                    rows.Controls.Add(info);
                }
            }
        }
        finally { rows.ResumeLayout(true); rendering = false; }
    }

    private async Task Download(Entry item)
    {
        if (ClosedPage || scanning || active.Length > 0 || State(item) != UpdatesController.STATUS_NEW) return;
        active = item.sha256;
        refresh.Enabled = false;
        detail.Text = $"Downloading {item.title}   ·   {item.size}";
        Render();
        var progress = new Progress<string>(s => { if (!ClosedPage && active == item.sha256) detail.Text = item.title + "   ·   " + s; });
        try
        {
            var package = await AsusPackage.DownloadAsync(item, progress, lifetime.Token);
            if (ClosedPage) { package.Dispose(); return; }
            downloads[item.sha256] = package;
            detail.Text = item.firmware
                ? "Verified firmware. Plug in AC, save work and have your recovery key ready. Do not interrupt ASUS setup."
                : $"Verified ASUS installer   ·   {item.title} {item.version}. Save work before starting.";
        }
        catch (Exception ex)
        {
            if (!ClosedPage) detail.Text = "Download or verification failed. Nothing was started. " + ex.Message;
        }
        finally
        {
            active = "";
            if (!ClosedPage) { refresh.Enabled = true; Render(); }
        }
    }

    private async Task Install(Entry item)
    {
        if (ClosedPage || scanning || active.Length > 0 || running.Count > 0 ||
            !downloads.TryGetValue(item.sha256, out var package)) return;
        if (item.firmware && SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Online)
        {
            detail.Text = "Connect AC power before starting firmware setup.";
            return;
        }
        active = item.sha256;
        running.Add(active);
        refresh.Enabled = false;
        downloads.Remove(active);
        Render();
        detail.Text = "Verifying installed version again…";
        string note = "";
        try
        {
            var current = await Feed(item.firmware, lifetime.Token);
            if (ClosedPage) return;
            if (current == null || !current.Any(e => e.title == item.title && e.version == item.version &&
                e.sha256 == item.sha256 && e.status == UpdatesController.STATUS_NEW))
                note = "Update eligibility changed. Setup was not started.";
            else
            {
                detail.Text = "ASUS setup is running. Follow the installer prompts.";
                int exit = await package.RunSetupAsync(lifetime.Token, item.firmware);
                if (exit is 3010 or 1641 || (item.firmware && exit == 0))
                {
                    AppConfig.Set(PendingKey(item), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString());
                    note = "Setup finished. Restart to verify the installed version.";
                }
                else note = exit == 0 ? "Setup exited. Versions rechecked." : $"Setup exited with code {exit}.";
            }
        }
        catch (Exception ex) { note = "Could not complete setup. " + ex.Message; }
        finally
        {
            package.Dispose();
            running.Remove(item.sha256);
            active = "";
            if (!ClosedPage) { refresh.Enabled = true; await Scan(note); }
        }
    }
}