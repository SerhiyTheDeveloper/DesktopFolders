# Changelog

What changed in each version. The section of a version becomes the description of its
GitHub release (see `.github/workflows/release.yml`), so write it for people who use the app.

## v0.5.0 — 2026-12-01

- **Customize a folder's look**: right-click a widget → Customize… to pick a tile colour (palette or any colour) and transparency, with a live preview and a reset to the standard look. The opened folder follows the same colour, with dark text on light colours.
- **Dragging an app out of a folder shows its real icon and name** under the mouse, at the size of your desktop icons, like dragging a shortcut in File Explorer (it used to be a generic placeholder).
- Files dragged from File Explorer onto a widget now keep showing their icon over the widget too.

## v0.4.0 — 2026-12-01

- **Reorder apps** in an opened folder by dragging one onto another.
- **Move apps in and out, like on a phone.** A desktop shortcut dragged into a folder leaves the desktop (it goes to the Recycle Bin, so it can be restored). An app dragged out of a folder becomes a shortcut where you drop it and leaves the folder.
- **Rename apps**: right-click an app in an opened folder → Rename.
- **English interface** by default. Ukrainian is available under Language in the widget and tray menus.

## v0.3.0 — 2026-12-01

- **Widgets show up right at logon.** A small launcher compiled to native code shows them as empty tiles within a few dozen milliseconds, together with your shortcuts, while the main app loads.
- **Startup timeline** in `%APPDATA%\DesktopFolders\startup.log`.
- **Cleaner uninstall**: once confirmed, nothing is written to disk any more.
- The program now has two files: `DesktopFolders.exe` (the launcher, start this one) and `DesktopFolders.App.exe`.

## v0.2.0 — 2026-11-30

- **Grid snapping**: widgets land on the desktop icon grid when you release them, like shortcuts.
- **Aligned with your shortcuts**: the tile lines up with the icons next to it, and its label with their labels.
- **Lock modes**: in place, horizontal position or vertical position.

## v0.1.0 — 2026-11-30

- First release: phone-style app folders on the Windows desktop.
- A 2×2 widget with mini icons opens in place; one click launches an app; up to 9 apps per folder.
- Add apps by dragging shortcuts or `.exe` files onto a widget; several folders; tray icon.
- Optional start with Windows through Task Scheduler; full uninstall from the tray menu or with `--uninstall`.
