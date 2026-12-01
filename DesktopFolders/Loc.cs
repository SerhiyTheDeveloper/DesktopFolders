namespace DesktopFolders;

/// <summary>
/// All user-visible texts in English (default) and Ukrainian.
/// The language is stored in config.json ("Language": "en" or "uk") and can be switched from the menus.
/// </summary>
public static class Loc
{
    public const string English = "en";
    public const string Ukrainian = "uk";

    public static string Language { get; set; } = English;

    private static bool Uk => Language == Ukrainian;
    private static string T(string en, string uk) => Uk ? uk : en;

    public static string Normalize(string? language) => language == Ukrainian ? Ukrainian : English;

    // ---- Folder names -------------------------------------------------------------------------
    public static string DefaultFolderName => T("Folder", "Папка");
    public static string NewFolderName => T("New folder", "Нова папка");

    // ---- Widget menu ---------------------------------------------------------------------------
    public static string Open => T("Open", "Відкрити");
    public static string AddApp => T("Add app…", "Додати програму…");
    public static string RenameFolderMenu => T("Rename…", "Перейменувати…");
    public static string Lock => T("Lock", "Закріпити");
    public static string LockInPlace => T("In place", "На місці");
    public static string LockInPlaceHint => T("doesn't move", "не рухається");
    public static string LockHorizontal => T("Horizontal position", "По горизонталі");
    public static string LockHorizontalHint => T("moves only ↕", "рух лише ↕");
    public static string LockVertical => T("Vertical position", "По вертикалі");
    public static string LockVerticalHint => T("moves only ↔", "рух лише ↔");
    public static string AlignToGrid => T("Align to grid", "Вирівнювати за сіткою");
    public static string Customize => T("Customize…", "Налаштувати вигляд…");

    // ---- Customize window ----------------------------------------------------------------------
    public static string CustomizeTitle(string name) => T($"Customize \"{name}\"", $"Вигляд папки «{name}»");
    public static string Color => T("Colour", "Колір");
    public static string OtherColor => T("Other colour…", "Інший колір…");
    public static string DefaultColorTip => T("Standard", "Стандартний");
    public static string Transparency => T("Transparency", "Прозорість");
    public static string ResetToDefault => T("Reset to default", "Скинути до стандартних");
    public static string Cancel => T("Cancel", "Скасувати");
    public static string Save => T("Save", "Зберегти");
    public static string DeleteFolder => T("Delete folder", "Видалити папку");
    public static string NewFolder => T("New folder", "Нова папка");
    public static string StartWithWindows => T("Start with Windows", "Запускати разом з Windows");
    public static string LanguageMenu => T("Language", "Мова");
    public static string Exit => T("Exit DesktopFolders", "Вийти з DesktopFolders");
    public static string EmptyFolderTip(string name) =>
        T($"{name}\nDrag apps or shortcuts here", $"{name}\nПеретягніть сюди програми або ярлики");

    // ---- Tray ------------------------------------------------------------------------------------
    public static string TrayTip => T("DesktopFolders — app folders on your desktop", "DesktopFolders — папки програм на робочому столі");
    public static string RemoveEverything => T("Remove everything and exit…", "Прибрати все з ПК і вийти…");
    public static string ExitShort => T("Exit", "Вийти");

    // ---- Opened folder ---------------------------------------------------------------------------
    public static string Add => T("Add", "Додати");
    public static string AddTip => T("Add an app (or drag it here)", "Додати програму (або перетягніть її сюди)");
    public static string RenameTitleTip => T("Click to rename", "Натисніть, щоб перейменувати");
    public static string ShowInExplorer => T("Show in File Explorer", "Показати у Провіднику");
    public static string RenameApp => T("Rename", "Перейменувати");
    public static string RemoveFromFolder => T("Remove from folder", "Прибрати з папки");
    public static string DragOutTip => T("Drag out of the folder to put it back on the desktop", "Перетягніть за межі папки, щоб повернути на робочий стіл");

    // ---- Dialogs ---------------------------------------------------------------------------------
    public static string ConfirmDeleteFolder(string name) => T(
        $"Delete the folder \"{name}\"?\n\nThe apps themselves are not deleted, only the folder disappears from the desktop.",
        $"Видалити папку «{name}»?\n\nСамі програми не видаляються — зникне лише папка з робочого столу.");
    public static string FolderFull(int max) => T(
        $"A folder can hold at most {max} apps.",
        $"У папці може бути не більше {max} програм.");
    public static string CannotLaunch(string name, string error) => T(
        $"Couldn't start \"{name}\".\n\n{error}",
        $"Не вдалося запустити «{name}».\n\n{error}");
    public static string PickAppTitle => T("Choose an app or shortcut", "Виберіть програму або ярлик");
    public static string PickAppFilter => T(
        "Apps and shortcuts (*.exe;*.lnk;*.url;*.appref-ms)|*.exe;*.lnk;*.url;*.appref-ms|All files (*.*)|*.*",
        "Програми та ярлики (*.exe;*.lnk;*.url;*.appref-ms)|*.exe;*.lnk;*.url;*.appref-ms|Усі файли (*.*)|*.*");
    public static string CannotSave(string error) => T(
        $"Couldn't save the settings.\n\n{error}",
        $"Не вдалося зберегти налаштування.\n\n{error}");
    public static string CannotChangeAutostart(string error) => T(
        $"Couldn't change autostart.\n\n{error}",
        $"Не вдалося змінити автозапуск.\n\n{error}");
    public static string SharedShortcutsKept(string names) => T(
        $"These shortcuts are shared by all users of this PC, and Windows only lets an administrator remove them from the desktop:\n\n{names}\n\nThey are in the folder now; you can delete them from the desktop yourself.",
        $"Ці ярлики спільні для всіх користувачів ПК, і прибрати їх з робочого столу Windows дозволяє лише адміністратору:\n\n{names}\n\nУ папку вони вже додані, а з робочого столу їх можна видалити вручну.");

    // ---- Uninstall -------------------------------------------------------------------------------
    public static string AlreadyRunning => T(
        "DesktopFolders is running right now.\n\nExit it first (tray icon → \"Exit\"), then try again.",
        "DesktopFolders зараз запущено.\n\nСпершу закрийте його: значок у треї → «Вийти», а потім повторіть.");
    public static string ConfirmUninstall(string dataDir) => T(
        "Remove DesktopFolders from this PC?\n\n" +
        "• autostart will be turned off;\n" +
        $"• the settings folder will be deleted ({dataDir}).\n\n" +
        "Your apps are not touched. Afterwards you can simply delete the DesktopFolders program folder.",
        "Прибрати DesktopFolders з цього ПК?\n\n" +
        "• вимкнеться автозапуск;\n" +
        $"• видалиться папка з налаштуваннями ({dataDir}).\n\n" +
        "Ваші програми не зачіпаються. Саму папку з програмою DesktopFolders після цього можна просто видалити.");
    public static string CannotDelete(string path, string error) => T(
        $"Couldn't delete {path}:\n{error}",
        $"Не вдалося видалити {path}:\n{error}");
    public static string UninstallDone => T(
        "Done. All DesktopFolders settings have been removed.",
        "Готово. Усі налаштування DesktopFolders прибрано.");

    // ---- Autostart errors ------------------------------------------------------------------------
    public static string NoProgramPath => T("Couldn't determine the program path.", "Не вдалося визначити шлях до програми.");
    public static string SchtasksFailed => T("Couldn't start schtasks.exe.", "Не вдалося запустити schtasks.exe.");
    public static string SchtasksHung => T("schtasks.exe is not responding.", "schtasks.exe не відповідає.");
}
