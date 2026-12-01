using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace DesktopFolders;

/// <summary>
/// "Start with Windows" via a Task Scheduler task with a logon trigger for the current user.
/// Unlike the Run registry key, such tasks are not put into Explorer's delayed startup queue,
/// so the widgets show up together with the desktop. No administrator rights are needed:
/// the task runs as the current user with normal (non-elevated) rights.
/// </summary>
public static class AutoStart
{
    // Old mechanism (versions up to 0.1): still cleaned up / migrated.
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "DesktopFolders";

    private static string UserId => WindowsIdentity.GetCurrent().Name;

    /// <summary>
    /// What autostart runs: the native launcher DesktopFolders.exe next to this app (it shows the
    /// widgets instantly and starts this app). Falls back to this exe when there is no launcher,
    /// e.g. when running from Visual Studio.
    /// </summary>
    private static string? LaunchPath
    {
        get
        {
            var launcher = Path.Combine(AppContext.BaseDirectory, "DesktopFolders.exe");
            return File.Exists(launcher) ? launcher : Environment.ProcessPath;
        }
    }
    private static string TaskName => $"DesktopFolders ({Environment.UserName})";

    public static bool IsEnabled => TaskExists() || RunKeyExists();

    public static void Set(bool enabled)
    {
        if (enabled)
            CreateTask();
        else
            DeleteTask();
        RemoveRunKey();
    }

    /// <summary>If autostart was enabled the old way (Run key), switch it to the scheduler task.</summary>
    public static void MigrateFromRunKey()
    {
        if (!RunKeyExists())
            return;
        try
        {
            CreateTask();
            RemoveRunKey();
        }
        catch
        {
            // Keep the Run key: slower start is better than no start.
        }
    }

    // ---- Task Scheduler ------------------------------------------------------------------

    private static bool TaskExists() => Schtasks("/Query", "/TN", TaskName).ExitCode == 0;

    private static void CreateTask()
    {
        var exe = LaunchPath ?? throw new InvalidOperationException("Не вдалося визначити шлях до програми.");
        var user = SecurityElement.Escape(UserId);

        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>DesktopFolders — папки програм на робочому столі. Запуск при вході в систему.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{user}</UserId>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{user}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{SecurityElement.Escape(exe)}</Command>
                </Exec>
              </Actions>
            </Task>
            """;

        var xmlPath = Path.Combine(Path.GetTempPath(), $"DesktopFolders-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(xmlPath, xml, Encoding.Unicode);
            var (code, output) = Schtasks("/Create", "/TN", TaskName, "/XML", xmlPath, "/F");
            if (code != 0)
                throw new InvalidOperationException(output);
        }
        finally
        {
            try { File.Delete(xmlPath); } catch { }
        }
    }

    private static void DeleteTask()
    {
        if (TaskExists())
        {
            var (code, output) = Schtasks("/Delete", "/TN", TaskName, "/F");
            if (code != 0)
                throw new InvalidOperationException(output);
        }
    }

    private static (int ExitCode, string Output) Schtasks(params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
            info.ArgumentList.Add(arg);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Не вдалося запустити schtasks.exe.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(15000))
        {
            try { process.Kill(); } catch { }
            return (-1, "schtasks.exe не відповідає.");
        }
        return (process.ExitCode, (stdout.Result + stderr.Result).Trim());
    }

    // ---- Old Run key ---------------------------------------------------------------------

    private static bool RunKeyExists()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunValueName) is string;
    }

    private static void RemoveRunKey()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(RunValueName, throwOnMissingValue: false);
    }
}
