using System.CommandLine;
using System.Diagnostics;
using LaunchAtLogin;
using LaunchAtLogin.EndToEnd;

var exePath = Environment.ProcessPath ?? throw new InvalidOperationException("Can't tell this process's exe path.");
var YOUR_APP_NAME = Path.GetFileNameWithoutExtension(exePath);
var registry = new CurrentUserRegistry();
var recordedSnapshots = RecordedRegistrySnapshots.Load();
var installOrCleanupLock = new Lock();

var acceptOption = new Option<bool>("--accept")
{
    Description = "Record the registry snapshots instead of verifying them. Only applies when starting a new run.",
};
var manualCommand = new Command("manual", "Run by a person, not launched at login.")
{
    acceptOption,
};
var installCommand = new Command("install", "Run by the test, in each startup entry's own exe, to add itself to startup apps.")
{
    Hidden = true,
};
var rootCommand = new RootCommand("End-to-end test of LaunchAtLogin. With no command, it assumes Windows launched it at login.")
{
    manualCommand,
    installCommand,
};
rootCommand.SetAction(_ => RecordLaunchAtLogin());
manualCommand.SetAction(parseResult => RunEndToEnd(shouldAcceptSnapshots: parseResult.GetValue(acceptOption)));
installCommand.SetAction(_ => InstallThisStartupEntry());
return rootCommand.Parse(args).Invoke();

int RecordLaunchAtLogin()
{
    var launchedEntry = StartupEntry.FindByExePath(exePath);
    if (launchedEntry is null)
    {
        Console.Error.WriteLine("This isn't a startup entry's exe. To run the test, pass: manual");
        return 1;
    }

    if (LoginProgress.HasLoggedInSinceStartupEntriesWereInstalled)
    {
        LoginProgress.RecordLaunch(launchedEntry);
    }

    return 0;
}

int InstallThisStartupEntry()
{
    // begin-snippet: create-startup-app
    var startupApp = new StartupApp(YOUR_APP_NAME);
    // end-snippet
    // begin-snippet: turn-on
    startupApp.TurnOn();
    // end-snippet
    if (StartupEntry.FindByExePath(exePath)?.SnapshotName == SnapshotName.AfterTurnOff)
    {
        return TurnOffThenUpdate(startupApp);
    }

    return 0;
}

int TurnOffThenUpdate(StartupApp startupApp)
{
    // begin-snippet: turn-off
    startupApp.TurnOff();
    // end-snippet
    // begin-snippet: add-to-startup-apps
    startupApp.AddToStartupApps(/*optional path to exe*/);
    // end-snippet
    // begin-snippet: is-on
    var isOn = startupApp.IsOn;
    //...
    // end-snippet
    if (isOn)
    {
        Console.Error.WriteLine("AddToStartupApps turned it back on after TurnOff.");
        return 1;
    }

    return 0;
}

int RunEndToEnd(bool shouldAcceptSnapshots)
{
    try
    {
        if (LoginProgress.IsWaitingForLogin)
        {
            StillWaitingForLogin();
        }
        else if (LoginProgress.HasLoggedInSinceStartupEntriesWereInstalled)
        {
            CheckWhichEntriesLaunched();
        }
        else
        {
            InstallStartupEntriesUnlessInterrupted(shouldAcceptSnapshots);
        }

        return 0;
    }
    catch (EndToEndFailureException failure)
    {
        Cleanup();
        Console.Error.WriteLine($"FAIL: {failure.Message}{Environment.NewLine}Removed from startup apps.");
        return 1;
    }
    catch
    {
        Cleanup();
        Console.Error.WriteLine("FAIL: unexpected error. Removed from startup apps.");
        throw;
    }
}

void InstallStartupEntriesUnlessInterrupted(bool shouldAcceptSnapshots)
{
    // Only while installing: once it's waiting for login, Ctrl+C must leave the entries in place.
    Console.CancelKeyPress += CleanupAndExit;
    try
    {
        InstallStartupEntries(shouldAcceptSnapshots);
    }
    finally
    {
        Console.CancelKeyPress -= CleanupAndExit;
    }
}

void CleanupAndExit(object? sender, ConsoleCancelEventArgs e)
{
    // Exit while holding the lock, so that no more entries can be installed after cleanup.
    lock (installOrCleanupLock)
    {
        Cleanup();
        Console.Error.WriteLine("Interrupted. Removed from startup apps.");
        Environment.Exit(1);
    }
}

void InstallStartupEntries(bool shouldAcceptSnapshots)
{
    // Task Manager can write StartupApproved values for entries nobody touched, so keep it closed except when testing it.
    TaskManager.WaitForPersonToClose();
    InstallAndCheckSettingsEntries(shouldAcceptSnapshots);
    InstallAndCheckTaskManagerEntries(shouldAcceptSnapshots);
    TaskManager.WaitForPersonToClose();
    InstallAndCheckEntriesWindowsHasNotChanged(shouldAcceptSnapshots);

    LoginProgress.StartWaitingForLogin();
    Console.WriteLine("""
        Installed every startup entry.

        Now log out and back in, without opening Task Manager first, then run:
          dotnet run --project LaunchAtLogin.EndToEnd -- manual
        """);
}

void InstallAndCheckSettingsEntries(bool shouldAcceptSnapshots)
{
    SnapshotName[] names = [SnapshotName.AfterSettingsTurnedOff, SnapshotName.AfterSettingsTurnedOn];
    InstallEntries(names);
    FlipSwitchInSettings(SnapshotName.AfterSettingsTurnedOff, "off");
    FlipSwitchInSettings(SnapshotName.AfterSettingsTurnedOn, "off");
    FlipSwitchInSettings(SnapshotName.AfterSettingsTurnedOn, "on");
    CheckEntries(names, shouldAcceptSnapshots);
}

void InstallAndCheckTaskManagerEntries(bool shouldAcceptSnapshots)
{
    SnapshotName[] names = [SnapshotName.AfterTaskManagerTurnedOff, SnapshotName.AfterTaskManagerTurnedOn];
    InstallEntries(names);
    TaskManager.Open();
    AskForChangeInTaskManager(SnapshotName.AfterTaskManagerTurnedOff, "Disable");
    AskForChangeInTaskManager(SnapshotName.AfterTaskManagerTurnedOn, "Disable");
    AskForChangeInTaskManager(SnapshotName.AfterTaskManagerTurnedOn, "Enable");
    CheckEntries(names, shouldAcceptSnapshots);
}

void InstallAndCheckEntriesWindowsHasNotChanged(bool shouldAcceptSnapshots)
{
    SnapshotName[] names = [SnapshotName.AfterTurnOn, SnapshotName.AfterTurnOff];
    InstallEntries(names);
    CheckEntries(names, shouldAcceptSnapshots);
}

void InstallEntries(IEnumerable<SnapshotName> names)
{
    foreach (var name in names)
    {
        var entry = new StartupEntry(name);
        lock (installOrCleanupLock)
        {
            entry.CreateExeFrom(exePath);
            RunInstallCommand(entry);
        }
    }
}

void CheckEntries(IEnumerable<SnapshotName> names, bool shouldAcceptSnapshots)
{
    foreach (var name in names)
    {
        var entry = new StartupEntry(name);
        CheckSnapshot(entry, shouldAcceptSnapshots);
        CheckIsOn(entry);
    }
}

void RunInstallCommand(StartupEntry entry)
{
    using var installProcess = Process.Start(new ProcessStartInfo(entry.ExePath, "install") { UseShellExecute = false })
        ?? throw new EndToEndFailureException($"Couldn't start {entry.ExePath}.");
    installProcess.WaitForExit();
    if (installProcess.ExitCode != 0)
    {
        throw new EndToEndFailureException($"{entry.AppName} couldn't install itself.");
    }
}

void CheckWhichEntriesLaunched()
{
    WaitForLaunchesAtLogin();

    var failures = StartupEntry.All
        .Where(entry => LoginProgress.HasLaunched(entry) != entry.ShouldLaunchAtLogin)
        .Select(entry => $"{entry.AppName}: expected launched at login to be {entry.ShouldLaunchAtLogin}, but it was {!entry.ShouldLaunchAtLogin}.")
        .ToList();
    if (failures.Count > 0)
    {
        throw new EndToEndFailureException(string.Join(Environment.NewLine, failures));
    }

    Cleanup();
    Console.WriteLine("PASS: the entries that were on launched at login, and the ones that were off didn't. Removed from startup apps.");
}

void WaitForLaunchesAtLogin()
{
    Console.WriteLine("Waiting for Windows to finish launching startup apps...");
    var stopwatch = Stopwatch.StartNew();
    while (!HaveAllExpectedEntriesLaunched() && stopwatch.Elapsed < TimeSpan.FromMinutes(2))
    {
        Thread.Sleep(TimeSpan.FromMilliseconds(250));
    }

    var timeForUnexpectedLaunchesToShowUp = TimeSpan.FromSeconds(15);
    Thread.Sleep(timeForUnexpectedLaunchesToShowUp);
}

bool HaveAllExpectedEntriesLaunched() => StartupEntry.All.Where(entry => entry.ShouldLaunchAtLogin).All(LoginProgress.HasLaunched);

void StillWaitingForLogin()
{
    Console.WriteLine("Still waiting: you haven't logged out and back in since the startup entries were installed.");
    foreach (var entry in StartupEntry.All)
    {
        var startupApp = new StartupApp(entry.AppName);
        Console.WriteLine($"  {startupApp.Name}: IsOn: {startupApp.IsOn}, Command: {startupApp.Command ?? "(missing)"}");
    }

    Console.WriteLine("Type 'reset' to remove them from startup apps and start over, or press Enter to keep waiting.");
    if (Console.ReadLine()?.Trim() == "reset")
    {
        Cleanup();
        Console.WriteLine("Reset.");
    }
}

void FlipSwitchInSettings(SnapshotName name, string onOrOff)
{
    var entry = new StartupEntry(name);
    Console.WriteLine($"Turning {entry.AppName} {onOrOff} in Settings...");
    FlipSwitchOrAskPerson(entry.AppName, onOrOff);
    WaitForIsOnToBe(onOrOff == "on", entry);
}

void FlipSwitchOrAskPerson(string appName, string onOrOff)
{
    try
    {
        SettingsStartupAppsPage.FlipSwitch(appName);
    }
    catch (Exception couldNotDriveSettings) when (couldNotDriveSettings is TimeoutException or InvalidOperationException or System.Runtime.InteropServices.COMException)
    {
        Console.WriteLine(couldNotDriveSettings.Message);
        Console.WriteLine($"In Settings > Apps > Startup, turn {appName} {onOrOff}.");
    }
}

void AskForChangeInTaskManager(SnapshotName name, string enableOrDisable)
{
    var entry = new StartupEntry(name);
    Console.WriteLine($"In Task Manager's Startup apps, right-click {entry.AppName} and choose {enableOrDisable}.");
    WaitForIsOnToBe(enableOrDisable == "Enable", entry);
}

void WaitForIsOnToBe(bool expectedIsOn, StartupEntry entry)
{
    var startupApp = new StartupApp(entry.AppName);
    var timeForPersonToFlipSwitch = TimeSpan.FromMinutes(5);
    var stopwatch = Stopwatch.StartNew();
    while (startupApp.IsOn != expectedIsOn)
    {
        if (stopwatch.Elapsed > timeForPersonToFlipSwitch)
        {
            throw new EndToEndFailureException($"Expected IsOn to become {expectedIsOn} for {entry.AppName}, but the registry has {TakeSnapshot(entry)}.");
        }

        Thread.Sleep(TimeSpan.FromMilliseconds(250));
    }
}

void CheckSnapshot(StartupEntry entry, bool shouldAcceptSnapshots)
{
    var name = entry.SnapshotName;
    var actual = TakeSnapshot(entry);
    if (shouldAcceptSnapshots)
    {
        recordedSnapshots.RecordAndSave(name, actual);
        Console.WriteLine($"Recorded {name}: {actual}");
    }
    else
    {
        recordedSnapshots.Verify(name, actual);
        Console.WriteLine($"Matches recording {name}: {actual}");
    }
}

void CheckIsOn(StartupEntry entry)
{
    var isOn = new StartupApp(entry.AppName).IsOn;
    if (isOn != entry.ShouldLaunchAtLogin)
    {
        throw new EndToEndFailureException($"Expected IsOn to be {entry.ShouldLaunchAtLogin} for {entry.AppName}, but it was {isOn}.");
    }
}

RegistrySnapshot TakeSnapshot(StartupEntry entry) => RegistrySnapshot.Take(registry, entry.AppName, entry.ExePath);

void Cleanup()
{
    lock (installOrCleanupLock)
    {
        foreach (var entry in StartupEntry.All)
        {
            var startupApp = new StartupApp(entry.AppName);
            // begin-snippet: remove-from-startup-apps
            startupApp.RemoveFromStartupApps();
            // end-snippet
        }

        LoginProgress.Clear();
    }
}
