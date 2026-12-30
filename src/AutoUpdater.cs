using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using Spectre.Console;

namespace v1ab.src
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

                string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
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

                // Look for the release .zip archive among attached assets
                string? downloadUrl = null;
                foreach (var asset in root.GetProperty("assets").EnumerateArray())
                {
                    string? assetName = asset.GetProperty("name").GetString();
                    if (assetName?.StartsWith("v1ab-", StringComparison.OrdinalIgnoreCase) == true &&
                        assetName?.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) == true)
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

                string tempNewExe = currentExePath + ".new";
                string tempZipPath = currentExePath + ".zip";

                await AnsiConsole.Progress()
                    .Columns(
                    [
                        new TaskDescriptionColumn(),
                        new ProgressBarColumn(),
                        new PercentageColumn(),
                        new DownloadedColumn(),    // Will show: 5.2 / 15.4 MB
                        new TransferSpeedColumn(), // Will show the speed: 4.5 MB/s
                        new SpinnerColumn()
                    ])
                    .StartAsync(async ctx =>
                    {
                        var task = ctx.AddTask($"[cyan]Downloading v{latestVersion}[/]");

                        using var downloadClient = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
                        downloadClient.DefaultRequestHeaders.UserAgent.ParseAdd("v1ab-updater");

                        // We request only the headers to immediately find out the file size
                        using var response = await downloadClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead);
                        response.EnsureSuccessStatusCode();

                        // Set the maximum value of the scale equal to the file size in bytes
                        task.MaxValue = response.Content.Headers.ContentLength ?? 15_000_000;

                        await using var contentStream = await response.Content.ReadAsStreamAsync();
                        await using var fileStream = new FileStream(tempZipPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);

                        byte[] buffer = new byte[8192];
                        int bytesRead;

                        while ((bytesRead = await contentStream.ReadAsync(buffer)) > 0)
                        {
                            await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead));
                            task.Increment(bytesRead); // Shift the scale exactly by the number of bytes downloaded
                        }

                        task.Value = task.MaxValue;
                        task.StopTask();
                    });

                bool extracted = false;
                using (var archive = ZipFile.OpenRead(tempZipPath))
                {
                    foreach (var entry in archive.Entries)
                    {
                        if (entry.Name.Equals("v1ab.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            entry.ExtractToFile(tempNewExe, overwrite: true);
                            extracted = true;
                            break; // Found and extracted, no need to check remaining files
                        }
                    }
                } // Here archive is closed and unlocked!

                // Delete used archive
                File.Delete(tempZipPath);
                if (!extracted) return;

                // Replacing the running .exe
                File.Move(currentExePath, oldExePath, overwrite: true);
                File.Move(tempNewExe, currentExePath, overwrite: true);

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
                string tempZipPath = currentExePath + ".zip";
                if (File.Exists(tempZipPath))
                {
                    try { File.Delete(tempZipPath); }
                    catch { }
                }
            }
        }
    }
}