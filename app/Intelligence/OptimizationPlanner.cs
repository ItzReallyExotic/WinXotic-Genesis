using System.Management;

namespace GHelper.Intelligence;

public static class OptimizationPlanner
{
    public static (double CapacityWh, int Percent, bool Charging, string Source) Battery()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT DesignedCapacity, FullChargedCapacity FROM BatteryStaticData");
            // Fall back to Win32_Battery for charge state; capacity is read from root\\WMI when present.
            double capacity = 0;
            try
            {
                using var full = new ManagementObjectSearcher("root\\WMI", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity");
                foreach (ManagementObject o in full.Get())
                {
                    using (o) if (o["FullChargedCapacity"] is uint wh && wh > 1000) capacity = wh / 1000.0;
                }
            }
            catch { }
            using var battery = new ManagementObjectSearcher("root\\CIMV2", "SELECT EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery");
            foreach (ManagementObject o in battery.Get())
            {
                using (o)
                {
                    int percent = Convert.ToInt32(o["EstimatedChargeRemaining"] ?? -1);
                    int status = Convert.ToInt32(o["BatteryStatus"] ?? 2);
                    return (capacity, Math.Clamp(percent, -1, 100), status == 2 || status == 6 || status == 7 || status == 8 || status == 9, status == 2 ? "AC" : "Battery");
                }
            }
            return (capacity, -1, false, "Unknown");
        }
        catch { return (0, -1, false, "Unknown"); }
    }

    public static OptimizationPlan Plan(string game, int? targetFps, double? batteryHours, string graphics)
    {
        var (capacityWh, percent, charging, source) = Battery();
        var conflicts = new List<string>();
        double? budget = null;
        int tdp = 15;
        if (batteryHours is > 0)
        {
            var pack = HardwareControl.EnergyNow();
            var available = GHelper.Battery.BatteryIntelligence.Usable(pack.remaining, pack.full, AppConfig.Get("runtime_reserve",10));
            double? overhead = Ally.SessionReport.Overhead;
            if (SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Offline || !available.HasValue || !overhead.HasValue || charging || !double.IsFinite(batteryHours.Value))
                return new OptimizationPlan(game,targetFps,batteryHours,graphics,0,null,null,
                    "No automatic power change. Measure current discharge and APU power in Pulse on battery first.", ["Insufficient current measurements."]);
            budget = Math.Round(available.Value / batteryHours.Value,1);
            tdp = (int)Math.Clamp(Math.Floor(budget.Value - overhead.Value),5,30);
            if (budget < overhead + 5) conflicts.Add("The requested runtime is below the measured minimum budget.");
            if (budget.Value < 9) conflicts.Add($"A {batteryHours:0.#} hour target needs about {budget:0.#} W total. That is below the minimum usable system budget on this device.");
        }
        else if (targetFps is >= 60) tdp = 25;
        else if (targetFps is >= 40) tdp = 18;
        else if (targetFps is > 0) tdp = 12;
        if (targetFps is >= 60 && batteryHours is > 0 && budget is < 18)
            conflicts.Add($"60 FPS usually needs more than the {budget:0.#} W total budget for {batteryHours:0.#} hours. Choose a lower FPS target or a shorter battery target.");
        if (targetFps is > 60 && tdp < 20)
            conflicts.Add("A target above 60 FPS is not realistic with the current power budget.");
        string graphicsText = string.IsNullOrWhiteSpace(graphics) ? "balanced" : graphics;
        if (graphicsText.Contains("best", StringComparison.OrdinalIgnoreCase) || graphicsText.Contains("max", StringComparison.OrdinalIgnoreCase))
        {
            if (tdp < 20) conflicts.Add("Maximum graphics quality conflicts with the low power budget. Expect a lower preset or fewer effects.");
        }
        string batteryText = percent >= 0 && capacityWh > 0 ? $"{percent}% ({source}), capacity {capacityWh:0.#} Wh" : "unavailable";
        string summary = $"Plan for {game}: TDP {tdp} W, profile {(tdp <= 10 ? "Silent" : tdp <= 18 ? "Balanced" : "Turbo")}, graphics {graphicsText}" +
            (targetFps is > 0 ? $", target {targetFps} FPS" : "") +
            (batteryHours is > 0 ? $", battery target {batteryHours:0.#} h (total budget {budget:0.#} W)" : "") +
            $". Battery: {batteryText}. Use the Pulse report to check actual frame delivery.";
        return new OptimizationPlan(game, targetFps, batteryHours, graphicsText, tdp, tdp <= 10 ? 2 : tdp <= 18 ? 0 : 1, budget, summary, conflicts.ToArray());
    }
}
