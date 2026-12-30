namespace GHelper;

public partial class SettingsForm
{
    private readonly CancellationTokenSource mixerScanStop = new();
    private Task<(string[] Lines, List<MixerInventory.Output> Outputs)>? mixerScan;
    private Form? mixerConnections;

    private void StartMixerDiscovery()
    {
        void Stop(object? s, EventArgs e)
        {
            Application.ApplicationExit -= Stop;
            mixerScanStop.Cancel();
            mixerConnections?.Close();
        }
        Application.ApplicationExit += Stop;
        Disposed += Stop;
        _ = RefreshMixerDiscovery();
    }

    private Task<(string[] Lines, List<MixerInventory.Output> Outputs)> RefreshMixerDiscovery()
    {
        if (mixerScan is { IsCompleted: false }) return mixerScan;
        var token = mixerScanStop.Token;
        return mixerScan = Task.Run(async () =>
        {
            var outputs = new List<MixerInventory.Output>();
            try
            {
                var lines = MixerInventory.Scan(outputs).ToList();
                var wave = await WaveLinkBridge.ProbeAsync(token);
                if (wave.Length > 0) lines.Add("Wave Link API · " + wave);
                return (lines.ToArray(), outputs);
            }
            catch (Exception) { return (new[] { "Discovery interrupted. Refresh to retry." }, outputs); }
        });
    }

    private void ShowMixerConnections()
    {
        if (mixerConnections is { IsDisposed: false }) { mixerConnections.Activate(); return; }
        var navy = Color.FromArgb(8, 16, 44);
        var cyan = Color.FromArgb(68, 238, 247);
        var form = mixerConnections = new Form { Text = "WinXotic  /  Mixer connections",
            BackColor = navy, ForeColor = Color.White, StartPosition = FormStartPosition.CenterScreen,
            ClientSize = new Size(536, 390), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false };
        Label Line(int y, string title) => new() { Text = title, Bounds = new(16,y,504,26), ForeColor = cyan };
        Button Key(int x, int width, string title) => new() { Bounds = new(x,338,width,36), Text = title,
            FlatStyle = FlatStyle.Flat, ForeColor = cyan, BackColor = navy };
        var status = Line(14, "");
        var devices = new ListBox { Bounds = new(16,44,504,154), HorizontalScrollbar = true,
            ForeColor = Color.White, BackColor = navy, BorderStyle = BorderStyle.None, SelectionMode = SelectionMode.None };
        var outputs = new ListBox { Bounds = new(16,236,504,94), HorizontalScrollbar = true,
            ForeColor = Color.White, BackColor = navy };
        var refresh = Key(16,124,"Refresh");
        var minus = Key(320,94,"− 2%");
        var plus = Key(426,94,"+ 2%");
        form.Controls.AddRange([status,devices,Line(208,"External Windows playback volume · affects every app on that output"),
            outputs,refresh,minus,plus]);
        bool busy = false;
        void Buttons()
        {
            refresh.Enabled = !busy;
            minus.Enabled = plus.Enabled = !busy && outputs.SelectedItem is MixerInventory.Output;
        }
        async Task Scan(int step)
        {
            if (busy || form.IsDisposed) return;
            busy = true;
            Buttons();
            var chosen = outputs.SelectedItem as MixerInventory.Output;
            try
            {
                if (step != 0 && chosen != null)
                {
                    var updated = await Task.Run(() => MixerInventory.Adjust(chosen.Id,step));
                    if (!form.IsDisposed) outputs.Items[outputs.Items.IndexOf(chosen)] = updated;
                    return;
                }
                var result = await RefreshMixerDiscovery();
                if (form.IsDisposed) return;
                devices.Items.Clear();
                devices.Items.AddRange(result.Lines);
                if (devices.Items.Count == 0) devices.Items.Add("No supported mixer software detected");
                outputs.Items.Clear();
                foreach (var item in result.Outputs)
                {
                    outputs.Items.Add(item);
                    if (item.Id == chosen?.Id) outputs.SelectedItem = item;
                }
                if (outputs.Items.Count == 0) outputs.Items.Add("No external playback controls available");
            }
            catch (Exception) { if (!form.IsDisposed) devices.Items.Add("Output unavailable. Refresh to reconnect."); }
            finally { busy = false; if (!form.IsDisposed) Buttons(); }
        }
        void Status() => status.Text = "BEACN Mix Create  ·  " + (AppConfig.Is("mix_create_off")
            ? "Disabled" : mixController?.Online == true ? "Connected  /  Dials, lights and LCD" : "Waiting for an available controller");
        var timer = new System.Windows.Forms.Timer { Interval = 5000 };
        timer.Tick += async (_,_) => { Status(); await Scan(0); };
        form.FormClosed += (_,_) => { timer.Dispose(); mixerConnections = null; };
        form.Shown += async (_,_) => { Status(); timer.Start(); await Scan(0); };
        refresh.Click += async (_,_) => await Scan(0);
        outputs.SelectedIndexChanged += (_,_) => Buttons();
        minus.Click += async (_,_) => await Scan(-2);
        plus.Click += async (_,_) => await Scan(2);
        form.Show();
    }
}
