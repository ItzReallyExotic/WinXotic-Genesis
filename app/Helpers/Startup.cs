using GHelper.Helpers;
using Microsoft.Win32;
using Microsoft.Win32.TaskScheduler;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;

public class Startup
{

    static string taskName = "GHelper";
    static string chargeTaskName = taskName + "Charge";
    static string runKeyName = "WinXoticGenesis";
    static string agentRunKeyName = "WinXoticAxiomAgent";
    static string agentArgument = "axiom-agent";
    static string runKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string strExeFilePath = Application.ExecutablePath.Trim();
    static string userTaskName = taskName + "_" + WindowsIdentity.GetCurrent().User.Value;
    static string userAgentTaskName = taskName + "Agent_" + WindowsIdentity.GetCurrent().User.Value;

    static Microsoft.Win32.TaskScheduler.Task? GetUserTask(TaskService taskService)
    {
        try
        {
            var task = taskService.GetTask(userTaskName);
            if (task != null) return task;

            var legacy = taskService.GetTask(taskName);
            var owner = legacy?.Definition.Principal.UserId ?? "";
            if (owner == WindowsIdentity.GetCurrent().User.Value ||
                string.Equals(owner.Split('\\').Last(), Environment.UserName, StringComparison.OrdinalIgnoreCase))
                return legacy;
        }
        catch (Exception e)
        {
            Logger.WriteLine("Can't read startup task: " + e.Message);
        }

        return null;
    }

    public static bool IsScheduled()
    {
        try
        {
            using (TaskService taskService = new TaskService())
                if (GetUserTask(taskService) != null) return true;
        }
        catch (Exception e)
        {
            Logger.WriteLine("Can't check startup task status: " + e.Message);
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKeyPath);
            return key?.GetValue(runKeyName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception e)
        {
            Logger.WriteLine("Can't check startup run key: " + e.Message);
            return false;
        }
    }

    // The independent Axiom agent runs as its own scheduled task. Task Scheduler runs actions
    // in sequence, so it cannot share the long-running WinXotic tray task.
    static bool IsAgentTask(Microsoft.Win32.TaskScheduler.Task? task) =>
        task != null && task.Definition.Actions.OfType<ExecAction>().Any(a =>
            strExeFilePath.Equals((a.Path ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
            && (a.Arguments ?? "").Contains(agentArgument, StringComparison.OrdinalIgnoreCase));

    static bool HasUserAgentTask(TaskService taskService)
    {
        try { return IsAgentTask(taskService.GetTask(userAgentTaskName)); }
        catch { return false; }
    }

    static bool TryRegisterAgentTask()
    {
        try
        {
            using TaskDefinition td = TaskService.Instance.NewTask();
            td.RegistrationInfo.Description = "WinXotic Genesis Axiom Independent Background Assistant";
            td.Triggers.Add(new LogonTrigger { UserId = WindowsIdentity.GetCurrent().Name });
            td.Triggers.Add(new SessionStateChangeTrigger { StateChange = TaskSessionStateChangeType.ConsoleConnect, UserId = WindowsIdentity.GetCurrent().Name, Delay = TimeSpan.FromSeconds(1) });
            td.Actions.Add(strExeFilePath, agentArgument, Path.GetDirectoryName(strExeFilePath));
            td.Principal.LogonType = TaskLogonType.InteractiveToken;
            td.Settings.StopIfGoingOnBatteries = false;
            td.Settings.DisallowStartIfOnBatteries = false;
            td.Settings.ExecutionTimeLimit = TimeSpan.Zero;
            td.Settings.MultipleInstances = TaskInstancesPolicy.IgnoreNew;
            TaskService.Instance.RootFolder.RegisterTaskDefinition(userAgentTaskName, td);
            Logger.WriteLine("Axiom agent task scheduled: " + strExeFilePath);
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Can't create Axiom agent task: " + ex.Message);
            return false;
        }
    }

    static bool ScheduleRunKey()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(runKeyPath);
            key?.SetValue(runKeyName, "\"" + strExeFilePath + "\" startup");
            key?.SetValue(agentRunKeyName, "\"" + strExeFilePath + "\" " + agentArgument);
            return true;
        }
        catch (Exception e)
        {
            Logger.WriteLine("Can't create startup run key: " + e.Message);
            return false;
        }
    }

    static void RemoveRunKey()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKeyPath, true);
            key?.DeleteValue(runKeyName, false);
            key?.DeleteValue(agentRunKeyName, false);
        }
        catch (Exception e)
        {
            Logger.WriteLine("Can't remove startup run key: " + e.Message);
        }
    }

    public static void ReScheduleAdmin()
    {
        if (ProcessHelper.IsUserAdministrator() && IsScheduled())
        {
            UnSchedule();
            Schedule();
        }
    }

    public static void StartupCheck()
    {
        using (TaskService taskService = new TaskService())
        {
            var task = GetUserTask(taskService);
            if (task != null)
            {
                try
                {
                    string action = (task.Definition.Actions.FirstOrDefault() as ExecAction)?.Path.Trim() ?? "";
                    bool needsReschedule = !HasUserAgentTask(taskService);
                    if (needsReschedule) Logger.WriteLine("Independent Axiom agent task is not registered");

                    if (!strExeFilePath.Equals(action, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!File.Exists(action))
                        {
                            Logger.WriteLine("Startup file doesn't exist: " + action);
                            needsReschedule = true;
                        }
                        else
                        {
                            try
                            {
                                var currentVer = Assembly.GetEntryAssembly().GetName().Version;
                                var fv = FileVersionInfo.GetVersionInfo(action).FileVersion.Split('.');
                                var scheduledVer = new Version(
                                    int.Parse(fv[0]),
                                    fv.Length > 1 ? int.Parse(fv[1]) : 0,
                                    fv.Length > 2 ? int.Parse(fv[2]) : 0,
                                    fv.Length > 3 ? int.Parse(fv[3]) : 0
                                );
                                if (currentVer > scheduledVer)
                                {
                                    Logger.WriteLine($"Startup file is older {scheduledVer}, current is {currentVer}");
                                    needsReschedule = true;
                                }
                            }
                            catch (Exception ex)
                            {
                                Logger.WriteLine("Can't compare assembly versions: " + ex.Message);
                            }
                        }
                    }

                    if (needsReschedule)
                    {
                        if (task.Definition.Principal.RunLevel == TaskRunLevel.Highest && !ProcessHelper.IsUserAdministrator())
                        {
                            ProcessHelper.RunAsAdmin();
                            return;
                        }
                        Logger.WriteLine("Rescheduling to: " + strExeFilePath);
                        UnSchedule();
                        Schedule();
                    }
                }
                catch (Exception ex)
                {
                    Logger.WriteLine($"Can't check startup task: {ex.Message}");
                }

                if (taskService.RootFolder.AllTasks.FirstOrDefault(t => t.Name == chargeTaskName) == null) ScheduleCharge();

            }
        }
    }

    public static void UnscheduleCharge()
    {
        using (TaskService taskService = new TaskService())
        {
            try
            {
                taskService.RootFolder.DeleteTask(chargeTaskName);
            }
            catch (Exception e)
            {
                Logger.WriteLine("Can't remove charge limit task: " + e.Message);
            }
        }
    }

    public static void ScheduleCharge()
    {

        if (strExeFilePath is null) return;

        using (TaskDefinition td = TaskService.Instance.NewTask())
        {
            td.RegistrationInfo.Description = "WinXotic Genesis Charge Limit";
            td.Triggers.Add(new BootTrigger());
            td.Triggers.Add(new EventTrigger
            {
                Subscription = "<QueryList><Query Id='0' Path='System'><Select Path='System'>*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27]]</Select></Query></QueryList>"
            }); 
            td.Actions.Add(strExeFilePath, "charge");

            td.Principal.UserId = "SYSTEM";
            td.Principal.LogonType = TaskLogonType.ServiceAccount;
            td.Principal.RunLevel = TaskRunLevel.Highest;

            td.Settings.MultipleInstances = TaskInstancesPolicy.IgnoreNew;
            td.Settings.StopIfGoingOnBatteries = false;
            td.Settings.DisallowStartIfOnBatteries = false;
            td.Settings.ExecutionTimeLimit = TimeSpan.FromSeconds(30);

            try
            {
                TaskService.Instance.RootFolder.RegisterTaskDefinition(chargeTaskName, td);
                Logger.WriteLine("Charge limit task scheduled: " + strExeFilePath);
            }
            catch (Exception e)
            {
                Logger.WriteLine("Can't create a charge limit task: " + e.Message);
            }
        }
    }

    public static bool Schedule(bool requestElevation = true)
    {

        using (TaskDefinition td = TaskService.Instance.NewTask())
        {

            td.RegistrationInfo.Description = "WinXotic Genesis Background Startup and Axiom Assistant";
            td.Triggers.Add(new LogonTrigger { UserId = WindowsIdentity.GetCurrent().Name });
            // ConsoleConnect = fast user switch back; no SessionUnlock, it fires on every unlock
            td.Triggers.Add(new SessionStateChangeTrigger { StateChange = TaskSessionStateChangeType.ConsoleConnect, UserId = WindowsIdentity.GetCurrent().Name, Delay = TimeSpan.FromSeconds(1) });
            td.Actions.Add(strExeFilePath, "startup", Path.GetDirectoryName(strExeFilePath));

            td.Principal.LogonType = TaskLogonType.InteractiveToken;
            // Default (Limited) runs at sign-in without a UAC prompt; hardware control works through the ASUS driver.

            td.Settings.StopIfGoingOnBatteries = false;
            td.Settings.DisallowStartIfOnBatteries = false;
            td.Settings.ExecutionTimeLimit = TimeSpan.Zero;
            td.Settings.MultipleInstances = TaskInstancesPolicy.IgnoreNew;

            try
            {
                TaskService.Instance.RootFolder.RegisterTaskDefinition(userTaskName, td);
                TryRegisterAgentTask();
                AppConfig.Set("startup_mouse_control", 1);
                AppConfig.Flush();
                Logger.WriteLine("Startup task scheduled: " + strExeFilePath);
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Can't create startup task: " + ex.Message);

                // A task created by an elevated installer can be read but not overwritten by a standard user.
                // Accept it when it already points at this executable, otherwise use the per-user Run key.
                try
                {
                    using var taskService = new TaskService();
                    var existing = GetUserTask(taskService);
                    var existingPath = (existing?.Definition.Actions.FirstOrDefault() as ExecAction)?.Path?.Trim() ?? "";
                    if (existing != null && strExeFilePath.Equals(existingPath, StringComparison.OrdinalIgnoreCase) && (HasUserAgentTask(taskService) || TryRegisterAgentTask()))
                    {
                        AppConfig.Set("startup_mouse_control", 1);
                        AppConfig.Flush();
                        Logger.WriteLine("Startup task already scheduled: " + strExeFilePath);
                        return true;
                    }
                }
                catch (Exception checkEx)
                {
                    Logger.WriteLine("Can't verify existing startup task: " + checkEx.Message);
                }

                if (ScheduleRunKey())
                {
                    AppConfig.Set("startup_mouse_control", 1);
                    AppConfig.Flush();
                    Logger.WriteLine("Startup run key scheduled: " + strExeFilePath);
                    return true;
                }

                if (requestElevation && !ProcessHelper.IsUserAdministrator())
                    ProcessHelper.RunAsAdmin("schedule-startup");
                else if (requestElevation && GHelper.Program.settingsForm != null)
                    GHelper.UI.ScreenNavigation.Message(GHelper.Program.settingsForm, "WinXotic Genesis could not create its startup task. Check the existing entry in Windows Task Scheduler.", "WinXotic Genesis Startup", MessageBoxButtons.OK);
                return false;
            }
        }

        ScheduleCharge();
        return true;

    }

    public static bool UnSchedule(bool requestElevation = true)
    {
        RemoveRunKey();
        using (TaskService taskService = new TaskService())
        {
            try
            {
                taskService.RootFolder.DeleteTask(userTaskName, false);
                taskService.RootFolder.DeleteTask(userAgentTaskName, false);
                if (GetUserTask(taskService) != null) taskService.RootFolder.DeleteTask(taskName);
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Can't remove startup task: " + ex.Message);
                if (requestElevation && !ProcessHelper.IsUserAdministrator())
                    ProcessHelper.RunAsAdmin("remove-startup");
                else if (requestElevation && GHelper.Program.settingsForm != null)
                    GHelper.UI.ScreenNavigation.Message(GHelper.Program.settingsForm, "WinXotic Genesis could not remove its startup task. Check the existing entry in Windows Task Scheduler.", "WinXotic Genesis Startup", MessageBoxButtons.OK);
                return false;
            }
        }

        UnscheduleCharge();
        return true;
    }
}
