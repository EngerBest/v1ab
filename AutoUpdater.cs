using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Spectre.Console;

namespace v1ab
{
    public static class AutoUpdater
    {
        private const string RepoOwner = "EngerBest";
        private const string RepoName = "v1ab";

        public static async Task UpdateAsync(string[] originalArgs)
        {
            string currentExePath = Environment.ProcessPath!;
            string oldExePath = currentExePath + ".old";

            // 1. Delete the backup copy from the update check, if it remains
            if (File.Exists(oldExePath))
                try { File.Delete(oldExePath); } catch {}

            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                // GitHub API requires a User-Agent header
                http.DefaultRequestHeaders.UserAgent.ParseAdd("v1ab-updater");

                string url = $"https://github.com/{RepoOwner}/{RepoName}/releases/latest";
                string json = await http.GetStringAsync(url);

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                // Read the release tag (for example, "v1.1.0") and remove the letter 'v'
                string tagName = root.GetProperty("tag_name").GetString() ?? "";
                if (!Version.TryParse(tagName.TrimStart('v', 'V'), out Version? latestVersion))
                    return;

                // Get the current version from v1ab.csproj
                Version currentVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
                // Compare only Major.Minor.Build (for example, 1.0.1)
                Version cleanCurrent = new(currentVersion.Major, currentVersion.Minor, Math.Max(0, currentVersion.Build));

                if (latestVersion <= cleanCurrent)
                    return; // Latest version installed

                // We are looking for “v1ab.exe” among the attached release files
                string? downloadUrl = null;
                foreach (var asset in root.GetProperty("assets").EnumerateArray())
                {
                    if (asset.GetProperty("name").GetString()?.Equals("v1ab.exe", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        downloadUrl = asset.GetProperty("browser_download_url").GetString();
                        break;
                    }
                }

                if (string.IsNullOrEmpty(downloadUrl))
                    return;

                // Ask the user
                if (!AnsiConsole.Confirm($"[yellow]New version v{latestVersion} is available![/] Update now?", defaultValue: true))
                    return;

                AnsiConsole.MarkupLine("[green]Updated successfully! Restarting...[/]");

                // Restart the new version with the same dragged files (args)
                var restartInfo = new ProcessStartInfo
                {
                    FileName = currentExePath,
                    UseShellExecute = true
                };
                foreach (var arg in originalArgs)
                    restartInfo.ArgumentList.Add(arg);

                Process.Start(restartInfo);
                Environment.Exit(0);
            }
            catch
            {
                // If there is no Internet, GitHub is inaccessible or there are no releases yet - quietly ignore and move on
            }
        }
    }
}