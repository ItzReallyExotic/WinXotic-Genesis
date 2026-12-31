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
    static readonly string userSid = WindowsIdentity.GetCurrent().User.Value;
    static readonly string userAccount = WindowsIdentity.GetCurrent().Name;
    static string userTaskName = taskName + "_" + userSid;
    static string userAgentTaskName = taskName + "Agent_" + userSid;

    static bool CurrentUser(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        if (id == userSid || string.Equals(id, userAccount, StringComparison.OrdinalIgnoreCase)) return true;
        // Task Scheduler can return a bare local name even when the task XML
        // contains a SID. Resolve aliases before comparing, never match by suffix.
        try
        {
            return new NTAccount(id).Translate(typeof(SecurityIdentifier)).Value == userSid;
        }
        catch (SystemException)
        {
            // Invalid, unmapped or inaccessible principal.
            return false;
        }
    }

    // Setup may have been started as administrator. The tray and Axiom must
    // still use the signed-in user's ordinary interactive token at logon.
    static void SetInteractiveUser(TaskDefinition definition)
    {
        definition.Principal.UserId = userSid;
        definition.Principal.LogonType = TaskLogonType.InteractiveToken;
        definition.Principal.RunLevel = TaskRunLevel.LUA;
    }

    static bool MatchesLogin(Microsoft.Win32.TaskScheduler.Task? task, string args)
    {
        if (task?.Enabled != true) return false;
        var definition = task.Definition;
        return definition.Principal.RunLevel == TaskRunLevel.LUA
            && definition.Principal.LogonType == TaskLogonType.InteractiveToken
            && CurrentUser(definition.Principal.UserId)
            && definition.Triggers.OfType<LogonTrigger>().Any(t => t.Enabled && CurrentUser(t.UserId))
            && definition.Actions.Count == 1 && definition.Actions.First() is ExecAction action
            && string.Equals(action.Path?.Trim(), strExeFilePath, StringComparison.OrdinalIgnoreCase)
            && action.Arguments == args;
    }

    static bool ElevatedLoginExists(TaskService service)
    {
        foreach (string name in new[] { userTaskName, userAgentTaskName, taskName })
        {
            using var task = service.GetTask(name);
            if (task?.Enabled == true && task.Definition.Principal.RunLevel == TaskRunLevel.Highest &&
                (name != taskName || CurrentUser(task.Definition.Principal.UserId))) return true;
        }
        return false;
    }

    static Microsoft.Win32.TaskScheduler.Task? GetUserTask(TaskService taskService)
    {
        try
        {
            var task = taskService.GetTask(userTaskName);
            if (task != null) return task;

            var legacy = taskService.GetTask(taskName);
            var owner = legacy?.Definition.Principal.UserId ?? "";
            if (CurrentUser(owner)) return legacy;
        }
        catch (Exception e)
        {
            Logger.WriteLine("Can't read startup task: " + e.Message);
        }

        return null;
    }

    public static bool VerifyInstalledStartup()
    {
        try
        {
            using var service = new TaskService();
            // A Run value cannot make a competing elevated tray safe.
            if (ElevatedLoginExists(service)) return false;
            using var tray = service.GetTask(userTaskName);
            if (MatchesLogin(tray, "startup") && HasUserAgentTask(service)) return true;
        }
        catch (Exception ex) { Logger.WriteLine("Startup task verification: " + ex.Message); }
        using var key = Registry.CurrentUser.OpenSubKey(runKeyPath);
        return Equals(key?.GetValue(runKeyName), "\"" + strExeFilePath + "\" startup")
            && Equals(key?.GetValue(agentRunKeyName), "\"" + strExeFilePath + "\" " + agentArgument);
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
    static bool HasUserAgentTask(TaskService taskService)
    {
        try
        {
            using var agent = taskService.GetTask(userAgentTaskName);
            return MatchesLogin(agent, agentArgument);
        }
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
            SetInteractiveUser(td);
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

                    if (ElevatedLoginExists(taskService))
                    {
                        // Background maintenance must never restart the entire GUI
                        // as administrator. Leave explicit startup controls available.
                        if (!ProcessHelper.IsUserAdministrator())
                        {
                            Logger.WriteLine("Elevated startup entry detected. Re-register Startup from WinXotic controls.");
                            return;
                        }
                        needsReschedule = true;
                    }
                    if (needsReschedule)
                    {
                        Logger.WriteLine("Rescheduling to: " + strExeFilePath);
                        if (UnSchedule(false)) Schedule(false);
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

            SetInteractiveUser(td);

            td.Settings.StopIfGoingOnBatteries = false;
            td.Settings.DisallowStartIfOnBatteries = false;
            td.Settings.ExecutionTimeLimit = TimeSpan.Zero;
            td.Settings.MultipleInstances = TaskInstancesPolicy.IgnoreNew;

            try
            {
                TaskService.Instance.RootFolder.RegisterTaskDefinition(userTaskName, td);
                if (!TryRegisterAgentTask()) throw new InvalidOperationException("Axiom startup registration failed");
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
                    if (ElevatedLoginExists(taskService))
                    {
                        Logger.WriteLine("Cannot use Run fallback over an elevated WinXotic startup task.");
                        if (requestElevation && !ProcessHelper.IsUserAdministrator())
                            ProcessHelper.RunAsAdmin("schedule-startup");
                        return false;
                    }
                    using var existing = taskService.GetTask(userTaskName);
                    if (MatchesLogin(existing, "startup") && (HasUserAgentTask(taskService) || TryRegisterAgentTask()))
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
