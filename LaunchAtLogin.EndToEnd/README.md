# End-to-end test

The unit tests use a fake registry, so they can't prove that Windows actually launches the app at login.
This test uses real startup entries, by having you log out and back in once.

It installs one startup entry for each case, side by side:

| Startup entry | How it's set up | Launches at login? |
| --- | --- | --- |
| `AfterTurnOn` | `TurnOn()` | Yes |
| `AfterTurnOff` | `TurnOff()`, then `AddToStartupApps()` as an updater would | No |
| `AfterSettingsTurnedOff` | Turned off in Settings | No |
| `AfterSettingsTurnedOn` | Turned off, then on, in Settings | Yes |
| `AfterTaskManagerTurnedOff` | Disabled in Task Manager | No |
| `AfterTaskManagerTurnedOn` | Disabled, then enabled, in Task Manager | Yes |

For each one, it checks three things:

1. The registry values that `StartupApp`, Settings, and Task Manager write match [registry-snapshots.json](registry-snapshots.json).
1. `IsOn` is right.
1. Windows launches it at login only if it's on.

The unit tests use the same `registry-snapshots.json` recording, so the fake registry can't drift from what Windows really stores.

It isn't part of `build-and-test.cmd` because it needs a person to log out and back in.

## Running it

It uses your real startup apps, under names that start with `LaunchAtLogin.EndToEnd.`.
It removes them when it finishes, passes or fails, or if you press Ctrl+C while it's installing them.

1. Run `dotnet run --project LaunchAtLogin.EndToEnd -- manual`.
   If Task Manager is open, it asks you to close it.
1. It installs the `AfterSettings` entries and flips their switches in `Settings` > `Apps` > `Startup`, using UI Automation.
   If it can't find a switch, it asks you to flip it.

   ![Settings > Apps > Startup, with a LaunchAtLogin.EndToEnd switch On](settings-startup.png)

1. It installs the `AfterTaskManager` entries, opens Task Manager, and tells you which `AfterTaskManager` entry to Disable or Enable in Startup apps, three times.
   It notices each change by itself, and gives up after five minutes.

   ![Task Manager's Startup apps page, with Disable in the right-click menu for a LaunchAtLogin.EndToEnd entry](task-manager-disable.png)

1. Close Task Manager when it asks.
   Then it installs the `AfterTurnOn` and `AfterTurnOff` entries.
   They come last because Task Manager can write `StartupApproved` values for entries nobody touched.
1. Log out and back in, without opening Task Manager first.
   Some console windows may flash by as the entries launch.
1. Run `dotnet run --project LaunchAtLogin.EndToEnd -- manual` again.
   It waits for Windows to finish launching startup apps, then says `PASS`, or which entries were wrong.

## Registry snapshots

As soon as each group of entries is set up, it reads each one's values in the `Run` and `StartupApproved` registry keys and compares them to [registry-snapshots.json](registry-snapshots.json).
The exe path and timestamp bytes are masked, so they match from run to run.
A mismatch fails the test.

If Windows' behavior really changed, or to record for the first time, start with `manual --accept`.
That writes the actual values into the file instead of comparing.
Review the diff before committing it.

Unit tests skip any snapshot that isn't recorded yet.

## How it knows what happened

- **Which entry launched:** a startup entry runs its exe with no arguments, so each entry has its own copy of the exe, named after it.
  The copy's file description is changed too, so that Task Manager shows a different name for each.
- **Launched at login, or by you:** only startup entries run with no arguments.
  That's why you always pass `manual`.
- **What launched:** each entry that launches leaves a file in `%TEMP%\LaunchAtLogin.EndToEnd.progress`.
- **Whether you've logged in since:** it checks that Explorer started after the entries were installed.

## If something goes wrong

Run it with `manual` before logging out to see each entry's startup command, and whether it's on.
Type `reset` there to remove them from your startup apps and start over.

If Explorer crashes and restarts before you log out, the test may think you've logged in.
Reset and start again.
