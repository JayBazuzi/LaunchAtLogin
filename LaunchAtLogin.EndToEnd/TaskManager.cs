using System.Diagnostics;

namespace LaunchAtLogin.EndToEnd;

static class TaskManager
{
    public static void Open() => Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true });

    /// <summary>Asks the person to close it, because Windows doesn't let a non-elevated process do that.</summary>
    public static void WaitForPersonToClose()
    {
        if (!IsRunning())
        {
            return;
        }

        Console.WriteLine("Close Task Manager to continue...");
        while (IsRunning())
        {
            Thread.Sleep(TimeSpan.FromMilliseconds(250));
        }
    }

    static bool IsRunning() => Process.GetProcessesByName("Taskmgr").Length > 0;
}
