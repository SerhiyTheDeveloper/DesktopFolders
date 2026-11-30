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
| Add an app | drag an `.exe`, a shortcut or a folder onto the widget, **or** click "+" in the open folder |
| Remove an app | right-click the app in the open folder → "Прибрати з папки" (Remove from folder) |
| Rename a folder | click its title in the open folder (Enter saves, Esc cancels) |
| Move a widget | press and drag it. When you release it, it snaps to the desktop icon grid, like shortcuts do. To move it freely, untick "Вирівнювати за сіткою" (Align to grid) in the widget's right-click menu |
| Lock a widget | right-click the widget → "Закріпити" (Lock) → "На місці" (in place: can't be dragged), "По горизонталі" (horizontal position fixed: moves only up and down) or "По вертикалі" (vertical position fixed: moves only left and right). Pick the checked mode again to unlock |
| New folder | right-click a widget or the tray icon → "Нова папка" (New folder) |
| Delete a folder | right-click the widget → "Видалити папку" (Delete folder). The apps themselves are not deleted |
| Close the folder | click outside it or press Esc |

When you add a shortcut, the folder keeps its own copy of it. You can delete the original from the desktop afterwards, just like moving an app into a folder on a phone.

The app runs in the background, with an icon in the system tray. Only one instance runs at a time: starting it again does nothing. While idle it uses no CPU and about 130–150 MB of RAM.

> The user interface is currently in Ukrainian.

## Requirements

- Windows 10/11 x64 (developed and tested on Windows 11)
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- For development: .NET 10 SDK or Visual Studio 2026

## Running

From the repository root:

```powershell
dotnet run --project DesktopFolders
```

### Standalone build

```powershell
dotnet publish DesktopFolders -c Release -o publish
```

The result is in `publish\`: run `DesktopFolders.exe` (the other files next to it are needed too). Release builds are precompiled with ReadyToRun, so the app starts in about half a second.

Copy the `publish\` contents to a permanent location, for example `%LOCALAPPDATA%\Programs\DesktopFolders`.

### Start with Windows

Right-click a widget → "Запускати разом з Windows" (Start with Windows). Autostart remembers the path of the running `.exe`, so turn it on only after the app is in its permanent location.

Autostart uses a Task Scheduler task with a logon trigger instead of the usual startup list. Windows launches startup-list apps with a delay, one by one, so the widgets would appear 15–20 seconds after the desktop. A scheduler task starts right at logon. If the app starts before Explorer has drawn the desktop, it waits for the desktop.

## What it changes on your PC

| What | Where |
|---|---|
| Settings (folders, apps, positions) | `%APPDATA%\DesktopFolders\config.json` |
| Copies of shortcuts added to folders | `%APPDATA%\DesktopFolders\Shortcuts` |
| Autostart (only if you turn it on) | Task Scheduler task `DesktopFolders (<user name>)`, which runs the app at logon as you, without admin rights |

Nothing else is touched:
- admin rights are never needed or requested;
- system settings are not changed;
- other apps are only read (for their icons) and launched when you click them;
- no network access.

## Uninstalling

Either:
- tray icon → "Прибрати все з ПК і вийти…" (Remove everything and exit);
- or exit the app and run:
  ```powershell
  DesktopFolders.exe --uninstall
  ```

Both turn off autostart and delete `%APPDATA%\DesktopFolders`. After that, just delete the app's folder.

## Troubleshooting

- Errors are logged to `%APPDATA%\DesktopFolders\error.log`.
- For a detailed log, set the environment variable `DESKTOPFOLDERS_DEBUG=1` before starting the app. It writes `%APPDATA%\DesktopFolders\debug.log`.

## How it works

The widget is an ordinary transparent window. It is owned by Explorer's desktop window (`Progman`) and always kept at the bottom of the window order, so it sits right on top of the wallpaper. Other windows cover it, and "Show desktop" (Win+D) does not hide it. Its size is two desktop icon cells in each direction, read from Explorer's icon list.

| File | Role |
|---|---|
| `App.xaml.cs` | startup, single instance, folder operations, saving, `--uninstall` |
| `FolderWidget` | the desktop widget: mini icons, click / drag / drop, context menu |
| `FolderPanel` | the opened folder: grows out of the widget, launches apps |
| `Models.cs` | data model and `config.json` storage |
| `ShortcutStore.cs` | the folder's own copies of shortcuts |
| `IconLoader.cs` | large app icons through the Windows Shell (`IShellItemImageFactory`) |
| `AppVisuals.cs` | shared app icon look, with a letter tile when there is no icon |
| `DesktopHost.cs` | finds the desktop window and the icon cell size |
| `AutoStart.cs` | autostart through Task Scheduler (`schtasks.exe`) |
| `TrayIcon.cs` | tray icon and its menu |
| `Native.cs` | WinAPI declarations |

## License

MIT, see [LICENSE](LICENSE).
