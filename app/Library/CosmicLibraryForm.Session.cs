using System.Diagnostics;
using GHelper.UI;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private readonly AmbientPanel consolePrompt = new()
    {
        Dock = DockStyle.Fill, Visible = false, BackColor = Color.FromArgb(23, 27, 41)
    };
    internal static bool ReduceMotion => AppConfig.Is("cosmic_console_reduce_motion") ||
        AppConfig.Is("cosmic_console_low_power");
    private bool controllerPrompts;
    private readonly Label inputHint = new GHelper.UI.CosmicLabel()
    {
        AutoSize = true, Text = "Enter  Select     Esc  Back", ForeColor = Color.FromArgb(168, 198, 205),
        Padding = new Padding(8, 13, 8, 0)
    };

    private void SetInputHint(bool controller)
    {
        if (controllerPrompts == controller) return;
        controllerPrompts = controller;
        inputHint.Text = controller ? "A  Select     B  Back     LB / RB  Browse" : "Enter  Select     Esc  Back";
    }

    private void OpenConsoleSettings()
    {
        if (launching) return;
        string[] preferences = ["cosmic_console_intro", "cosmic_console_reduce_motion", "cosmic_console_low_power"];
        string[] labels = ["Crown animation", "Reduced motion", "Low power"];
        var controls = preferences.Select((key, index) =>
        {
            bool Enabled() => index == 0 ? AppConfig.IsNotFalse(key) : AppConfig.Is(key);
            string Caption() => $"{labels[index]}: {(Enabled() ? "On" : "Off")}";
            var toggle = LibraryButton(Caption(), index);
            toggle.Click += (_, _) =>
            {
                AppConfig.Set(key, Enabled() ? 0 : 1);
                toggle.Text = toggle.AccessibleName = Caption();
                UpdateLiveActivity();
            };
            return (Button)toggle;
        }).ToArray();
        ShowConsolePanel("Console settings",
            "WinXotic starts in the background at sign-in. Open the library from the HUD. Low power also pauses automatic cinematic trailers.",
            [.. controls, Button("Live Backgrounds", OpenLiveBackgrounds, 2), Button("Power", OpenPowerMenu, 6),
                Button("Quick settings", OpenConsoleQuickSettings, 4), Button("Command Center", OpenHudPerformance, 0),
                Button("Back", CloseConsolePanel, 7)]);
    }

    private void OpenConsoleQuickSettings()
    {
        ShowConsolePanel("Quick settings", "Wi-Fi, Bluetooth and audio device settings open in Windows.",
            Button("Back", OpenConsoleSettings, 7), Button("Wi-Fi", () => OpenWindowsSetting("network-wifi"), 2),
            Button("Bluetooth", () => OpenWindowsSetting("bluetooth"), 5),
            Button("Audio devices", () => OpenWindowsSetting("sound"), 6),
            Button("Volume down", () => KeyboardHook.KeyPress(Keys.VolumeDown), 1),
            Button("Volume up", () => KeyboardHook.KeyPress(Keys.VolumeUp), 1),
            Button("Brightness and performance", OpenHudPerformance, 0));
        consoleBack = OpenConsoleSettings;
    }

    private void OpenHudPerformance()
    {
        var hud = TopLevelControl as SettingsForm;
        Close();
        hud?.ReturnToPerformance();
    }

    private void OpenWindowsSetting(string page)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowConsolePanel("Could not open Settings", ex.Message, Button("Back", OpenConsoleQuickSettings, 7));
            consoleBack = OpenConsoleQuickSettings;
        }
    }

    private void OpenPowerMenu()
    {
        ShowConsolePanel("Power", SystemInformation.PowerStatus.BatteryLifePercent is >= 0 and <= 1 and var charge
            ? $"Battery {charge:P0}" : "Choose a power action.",
            Button("Back", OpenConsoleSettings, 7), Button("Return to desktop", ReturnToDesktop, 1),
            Button("Sleep", () => ConfirmPower("Sleep", () =>
            {
                if (!Application.SetSuspendState(PowerState.Suspend, false, false))
                    throw new InvalidOperationException("Windows declined the sleep request.");
            }), 2),
            Button("Restart", () => ConfirmPower("Restart", () => RequestShutdown("/r")), 4),
            Button("Shut down", () => ConfirmPower("Shut down", () => RequestShutdown("/s")), 6));
        consoleBack = OpenConsoleSettings;
    }

    private void ConfirmPower(string title, Action action)
    {
        ShowConsolePanel(title, "Save your work before continuing.", Button("Cancel", OpenPowerMenu, 7),
            Button(title, () =>
            {
                try { action(); }
                catch (Exception ex)
                {
                    ShowConsolePanel("Power action failed", ex.Message, Button("Back", OpenPowerMenu, 7));
                }
            }, 6));
        consoleBack = OpenPowerMenu;
    }

    private static void RequestShutdown(string operation)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, ArgumentList = { operation, "/t", "0" }
        }) ?? throw new InvalidOperationException("Windows did not start the power command.");
    }

    private void ReturnToDesktop()
    {
        returnOnClose = false;
        Close();
    }

    private async Task ShowConsoleIntroAsync()
    {
        ShowConsolePanel("WinXotic", "Your handheld. Your rules.");
        var token = libraryLifetime.Token;
        var crown = consolePrompt.Controls[0].Controls.OfType<PictureBox>().Single();
        long started = Environment.TickCount64;
        try
        {
            while (!crown.IsDisposed && Environment.TickCount64 - started < 650)
            {
                double progress = Math.Clamp((Environment.TickCount64 - started) / 650d, 0, 1);
                crown.Size = new Size(LibraryPixels((int)(48 + 24 * Math.Sin(progress * Math.PI / 2))),
                    LibraryPixels((int)(48 + 24 * Math.Sin(progress * Math.PI / 2))));
                await Task.Delay(33, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        if (!closing && !crown.IsDisposed) CloseConsolePanel();
    }

    private bool NavigateConsolePanel(ushort input, int pressed)
    {
        if (!consolePrompt.Visible) return false;
        if (launching || !ScreenNavigation.CanHandleBack(this)) return true;
        if (HandleConsoleShoulders(input, pressed)) { heldDirection = 0; return true; }
        if ((pressed & 0x1000) != 0) ActivateConsoleAction();
        else
        {
            int direction = ControllerNavigation.RepeatDirection(input, pressed, ref heldDirection, ref nextRepeat);
            if (direction != 0) MoveConsoleAction(direction);
        }
        return true;
    }
}
