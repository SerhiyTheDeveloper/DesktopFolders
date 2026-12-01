# DesktopFolders

**English** | [Українська](README.uk.md)

Phone-style app folders for the Windows desktop.

- A folder lives on the desktop as a widget the size of **2×2 icons**, showing mini icons of the apps inside.
- **One click** on the widget opens the folder **in the same place**, slightly larger.
- **One click** on an app launches it and closes the folder.
- A folder holds up to **9 apps** (3×3 grid).

## Usage

| Action | How |
|---|---|
| Open a folder | click the widget |
| Add an app | drag a shortcut, an `.exe` or a folder onto the widget or into the open folder, **or** click "+" in the open folder |
| Reorder apps | in the open folder, drag an app onto another one |
| Move an app back to the desktop | drag it out of the open folder and drop it on the desktop (or into any folder in File Explorer) |
| Rename an app | right-click it in the open folder → "Rename" (Enter saves, Esc cancels) |
| Remove an app | right-click it in the open folder → "Remove from folder" |
| Rename a folder | click its title in the open folder (Enter saves, Esc cancels) |
| Move a widget | press and drag it. When you release it, it snaps to the desktop icon grid, like shortcuts do. To move it freely, untick "Align to grid" in the widget's right-click menu |
| Lock a widget | right-click the widget → "Lock" → "In place" (can't be dragged), "Horizontal position" (moves only up and down) or "Vertical position" (moves only left and right). Pick the checked mode again to unlock |
| New folder | right-click a widget or the tray icon → "New folder" |
| Change a folder's colour and transparency | right-click the widget → "Customize…". Changes show right away; "Save" keeps them, "Cancel" puts back what was there, "Reset to default" returns to the standard look |
| Delete a folder | right-click the widget → "Delete folder". The apps themselves are not deleted |
| Change the language | right-click a widget or the tray icon → "Language" → English / Українська |
| Close the folder | click outside it or press Esc |

**Moving apps in and out, like on a phone.** A desktop shortcut you drag into a folder leaves the desktop: the folder keeps its own copy and the original goes to the Recycle Bin, so it can be restored. Shortcuts shared by all users of the PC can only be removed by an administrator; those stay on the desktop and you are told so. An app you drag out of a folder becomes a shortcut with the app's name where you drop it, and leaves the folder.

The app runs in the background, with an icon in the system tray. Only one instance runs at a time: starting it again does nothing. While idle it uses no CPU and about 130–150 MB of RAM.

> The interface is in English by default; Ukrainian is available in the "Language" menu.

## Requirements

- Windows 10/11 x64 (developed and tested on Windows 11)
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- For development: .NET 10 SDK or Visual Studio 2026, with the "Desktop development with C++" workload (needed to compile the launcher to native code)

## Running

From the repository root, to try the main app without the launcher:

```powershell
dotnet run --project DesktopFolders
```

### Standalone build

```powershell
.\publish.ps1
```

The result is in `publish\DesktopFolders\`: run `DesktopFolders.exe` (the other files next to it are needed too). Add `-SelfContained` to bundle .NET into the app, or `-Output <folder>` to build somewhere else.

Copy the folder to a permanent location, for example `%LOCALAPPDATA%\Programs\DesktopFolders`, or build straight into it:

```powershell
.\publish.ps1 -Output "$env:LOCALAPPDATA\Programs\DesktopFolders"
```

The program has two parts in one folder:

| File | What it is |
|---|---|
| `DesktopFolders.exe` | a small launcher compiled to native code. It starts instantly, shows the widgets as empty tiles right away and starts the main app |
| `DesktopFolders.App.exe` (+ `.dll`) | the main app (WPF). Once its widgets are on screen with their icons, the launcher's tiles disappear and the launcher exits |

Right after logon, loading .NET and WPF takes several seconds while Windows starts everything else. The launcher doesn't need either, so the widgets show up together with the desktop shortcuts and fill in a few seconds later.

### Start with Windows

Right-click a widget → "Start with Windows". Autostart remembers the path of the running `.exe`, so turn it on only after the app is in its permanent location.

Autostart uses a Task Scheduler task with a logon trigger instead of the usual startup list. Windows launches startup-list apps with a delay, one by one, so the widgets would appear 15–20 seconds after the desktop. A scheduler task starts right at logon. If the app starts before Explorer has drawn the desktop, it waits for the desktop.

## What it changes on your PC

| What | Where |
|---|---|
| Settings (folders, apps, positions) | `%APPDATA%\DesktopFolders\config.json` |
| Copies of shortcuts added to folders | `%APPDATA%\DesktopFolders\Shortcuts` |
| Pictures of the widgets (empty tiles) for the launcher | `%APPDATA%\DesktopFolders\snapshots` |
| Autostart (only if you turn it on) | Task Scheduler task `DesktopFolders (<user name>)`, which runs the app at logon as you, without admin rights |

Nothing else is touched:
- admin rights are never needed or requested;
- system settings are not changed;
- other apps are only read (for their icons) and launched when you click them;
- no network access.

## Uninstalling

Either:
- tray icon → "Remove everything and exit…";
- or exit the app and run:
  ```powershell
  DesktopFolders.exe --uninstall
  ```

Both turn off autostart and delete `%APPDATA%\DesktopFolders`. After that, just delete the app's folder.

## Troubleshooting

- Errors are logged to `%APPDATA%\DesktopFolders\error.log`.
- The timeline of the last start (when the desktop became ready, when each widget appeared) is in `%APPDATA%\DesktopFolders\startup.log`. It is overwritten on every start.
- For a detailed log, set the environment variable `DESKTOPFOLDERS_DEBUG=1` before starting the app. It writes `%APPDATA%\DesktopFolders\debug.log`.

## How it works

The widget is an ordinary transparent window. It is owned by Explorer's desktop window (`Progman`) and always kept at the bottom of the window order, so it sits right on top of the wallpaper. Other windows cover it, and "Show desktop" (Win+D) does not hide it. Its size is two desktop icon cells in each direction, read from Explorer's icon list.

| File | Role |
|---|---|
| `DesktopFolders.Launcher/Program.cs` | the native launcher: starts the app, shows the saved tiles until the app is ready |
| `App.xaml.cs` | startup, single instance, folder operations, saving, `--uninstall` |
| `SnapshotStore.cs` | saves the tiles for the launcher and tells it when the real widgets are on screen |
| `StartupLog.cs` | `startup.log`, the timeline of the last start |
| `FolderWidget` | the desktop widget: mini icons, click / drag / drop, context menu |
| `FolderPanel` | the opened folder: grows out of the widget, launches apps |
| `Models.cs` | data model and `config.json` storage |
| `ShortcutStore.cs` | the folder's own copies of shortcuts |
| `DesktopShortcuts.cs` | moving shortcuts between the desktop and folders (Recycle Bin, shortcuts for dragging out) |
| `Loc.cs` | all interface texts in English and Ukrainian |
| `FolderStyle.cs`, `CustomizeWindow` | a folder's colour and transparency, and the window to change them |
| `IconLoader.cs` | large app icons through the Windows Shell (`IShellItemImageFactory`) |
| `AppVisuals.cs` | shared app icon look, with a letter tile when there is no icon |
| `DesktopHost.cs` | finds the desktop window and the icon cell size |
| `AutoStart.cs` | autostart through Task Scheduler (`schtasks.exe`) |
| `TrayIcon.cs` | tray icon and its menu |
| `Native.cs` | WinAPI declarations |

## Releasing a new version

Releases are built by GitHub Actions (`.github/workflows/release.yml`):

1. Bump `<Version>` in `DesktopFolders/DesktopFolders.csproj` and `DesktopFolders.Launcher/DesktopFolders.Launcher.csproj`, and describe the changes in a new `## vX.Y.Z` section of [CHANGELOG.md](CHANGELOG.md). Commit and push.
2. Tag the commit: `git tag vX.Y.Z` and `git push origin vX.Y.Z`.
3. GitHub builds both zips and creates a **draft** release with them, `SHA256SUMS.txt` and a description made from the CHANGELOG section. Review it under Releases and click Publish.

Every push to `main` is built too, and the zips can be downloaded from that run on the Actions tab for a week.

## License

MIT, see [LICENSE](LICENSE).
