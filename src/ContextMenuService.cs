using Microsoft.Win32;

namespace v1ab.Src
{
    public static class ContextMenuService
    {
        private const string MenuKeyName = "v1ab";
        private const string MenuTitle = "Compress with v1ab";
        private static readonly string[] VideoExtensions = [".mp4", ".mkv", ".mov", ".avi", ".webm"];

        private static void RegisterShellKey(string baseSubKey, string exePath, string argPlaceholder)
        {
            if (!OperatingSystem.IsWindows()) return;

            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{baseSubKey}\shell\{MenuKeyName}");

            key.SetValue("", MenuTitle);
            key.SetValue("Icon", $"\"{exePath}\",0");

            using var cmdKey = key.CreateSubKey("command");

            cmdKey.SetValue("", $"\"{exePath}\" \"{argPlaceholder}\"");
        }

        public static bool IsInstalled()
        {
            if (!OperatingSystem.IsWindows()) return false;

            return Registry.CurrentUser.OpenSubKey(@"Software\Classes\Directory\shell\v1ab") != null;
        }

        public static void Install()
        {
            string exePath = Environment.ProcessPath!;

            RegisterShellKey("Directory", exePath, "%1");
            RegisterShellKey(@"Directory\Background", exePath, "%V");
            foreach (string ext in VideoExtensions)
            {
                RegisterShellKey($@"SystemFileAssociations\{ext}", exePath, "%1");
            }
        }

        public static void Uninstall()
        {
            if (!OperatingSystem.IsWindows()) return;

            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\Directory\shell\{MenuKeyName}", throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\Directory\Background\shell\{MenuKeyName}", throwOnMissingSubKey: false);
            foreach (string ext in VideoExtensions)
            {
                Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\SystemFileAssociations\{ext}\shell\{MenuKeyName}", throwOnMissingSubKey: false);
            }
        }
    }
}