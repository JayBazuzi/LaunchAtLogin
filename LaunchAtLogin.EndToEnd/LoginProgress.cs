using System.Diagnostics;
using System.Globalization;

namespace LaunchAtLogin.EndToEnd;

/// <summary>Files in %TEMP% that remember, across logging out and back in, when the wait for login started and which entries launched since.</summary>
static class LoginProgress
{
    static readonly string DirectoryPath = Path.Combine(Path.GetTempPath(), "LaunchAtLogin.EndToEnd.progress");

    static readonly string WaitingSinceFilePath = Path.Combine(DirectoryPath, "waiting-since.txt");

    public static bool IsWaitingForLogin => File.Exists(WaitingSinceFilePath) && !HasLoggedInSinceWaitStarted();

    public static bool HasLoggedInSinceStartupEntriesWereInstalled => File.Exists(WaitingSinceFilePath) && HasLoggedInSinceWaitStarted();

    public static void StartWaitingForLogin()
    {
        Clear();
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(WaitingSinceFilePath, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
    }

    public static void RecordLaunch(StartupEntry entry) => File.WriteAllText(LaunchedFilePath(entry), string.Empty);

    public static bool HasLaunched(StartupEntry entry) => File.Exists(LaunchedFilePath(entry));

    public static void Clear()
    {
        if (Directory.Exists(DirectoryPath))
        {
            Directory.Delete(DirectoryPath, recursive: true);
        }
    }

    static string LaunchedFilePath(StartupEntry entry) => Path.Combine(DirectoryPath, $"{entry.SnapshotName}.launched");

    static bool HasLoggedInSinceWaitStarted()
    {
        var waitingSinceUtc = DateTime.Parse(File.ReadAllText(WaitingSinceFilePath), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        return Process.GetProcessesByName("explorer").Any(explorer => explorer.StartTime.ToUniversalTime() > waitingSinceUtc);
    }
}
