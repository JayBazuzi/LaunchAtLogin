using System.Text;

namespace LaunchAtLogin.EndToEnd;

/// <summary>
/// One of the startup entries that the end-to-end test installs side by side.
/// A startup entry has no arguments, so each one has its own copy of the exe, named after the entry, to tell which one launched.
/// </summary>
record StartupEntry(SnapshotName SnapshotName)
{
    /// <summary>The AssemblyTitle in the project file. It's padded to make room for the longest <see cref="AppName"/>.</summary>
    const string FileDescriptionPlaceholder = "LaunchAtLogin.EndToEnd (replaced in each startup entry's exe)";

    public static IReadOnlyList<StartupEntry> All { get; } = [.. Enum.GetValues<SnapshotName>().Select(name => new StartupEntry(name))];

    public string AppName => $"LaunchAtLogin.EndToEnd.{SnapshotName}";

    public string ExePath => Path.Combine(AppContext.BaseDirectory, $"{AppName}.exe");

    public bool ShouldLaunchAtLogin => SnapshotName
        is SnapshotName.AfterTurnOn
        or SnapshotName.AfterSettingsTurnedOn
        or SnapshotName.AfterTaskManagerTurnedOn;

    public static StartupEntry? FindByExePath(string exePath) => All.FirstOrDefault(entry => string.Equals(entry.ExePath, exePath, StringComparison.OrdinalIgnoreCase));

    /// <summary>Copies the exe, changing its file description because that's the name Task Manager shows.</summary>
    public void CreateExeFrom(string originalExePath)
    {
        var exeBytes = File.ReadAllBytes(originalExePath);
        var placeholderBytes = Encoding.Unicode.GetBytes(FileDescriptionPlaceholder);
        var placeholderOffset = exeBytes.AsSpan().IndexOf(placeholderBytes);
        if (placeholderOffset < 0)
        {
            throw new EndToEndFailureException($"Can't find the file description '{FileDescriptionPlaceholder}' in {originalExePath}.");
        }

        var paddedAppName = AppName.PadRight(FileDescriptionPlaceholder.Length, '\0');
        Encoding.Unicode.GetBytes(paddedAppName).CopyTo(exeBytes, placeholderOffset);
        File.WriteAllBytes(ExePath, exeBytes);
    }
}
