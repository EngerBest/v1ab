using Spectre.Console;
using Spectre.Console.Rendering;
using System.Diagnostics;

namespace v1ab.Src
{
    public static class MenuUtils
    {
        public static EncodeMode AskMode()
        {
            var choice = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Select [green]compression mode[/]:")
                    .AddChoices(
                    [
                        "Auto (Smart decision CPU / GPU)",
                        "Speed (Force using GPU)",
                        "Quality (Force using CPU)"
                    ]));

            return choice switch
            {
                "Auto (Smart decision CPU / GPU)" => EncodeMode.Auto,
                "Speed (Force using GPU)" => EncodeMode.SpeedGpu,
                "Quality (Force using CPU)" => EncodeMode.QualityCpu,
                _ => EncodeMode.Auto
            };
        }

        public static string AskFormat()
        {
            var choice = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Select [green]output container format[/]:")
                    .AddChoices(
                    [
                        ".mkv (Matroska - Best compatibility for AV1 & subtitles)",
                        ".mp4 (MPEG-4 - Universal playback)"
                    ]));

            return choice.StartsWith(".mp4") ? ".mp4" : ".mkv";
        }

        public static QualityLevel AskQuality()
        {
            var choice = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Select [green]target quality[/]:")
                    .AddChoices(
                    [
                        "High (VMAF 95 - YouTube / Visually lossless)",
                        "Balanced (VMAF 92 - Archive / Best size/quality ratio)",
                        "Compact (VMAF 88 - Limited space / Maximum compression)"
                    ]));

            return choice switch
            {
                "High (VMAF 95 - YouTube / Visually lossless)" => QualityLevel.High,
                "Balanced (VMAF 92 - Archive / Best size/quality ratio)" => QualityLevel.Balanced,
                "Compact (VMAF 88 - Limited space / Maximum compression)" => QualityLevel.Compact,
                _ => QualityLevel.High
            };
        }

        public static void ShowPlan(List<PlanItem> tasks, QualityLevel defaultQuality, string cpuName, string gpuName)
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .Title("[yellow]File Processing Plan[/]");

            // Add columns
            table.AddColumn("File");
            table.AddColumn("Resolution");
            table.AddColumn("Duration");
            table.AddColumn("Engine");
            table.AddColumn("Est. Time");
            table.AddColumn("Audio Codec");
            table.AddColumn("Quality");

            TimeSpan totalDuration = TimeSpan.Zero;
            TimeSpan totalEst = TimeSpan.Zero;
            // Fill in the lines
            foreach (var item in tasks)
            {
                string fileName = Path.GetFileName(item.Info.FilePath).EscapeMarkup();
                string resolution = $"{item.Info.Width}x{item.Info.Height}";
                string duration = item.Info.Duration.ToString(@"hh\:mm\:ss");
                string engine = item.UseGpu
                    ? "[cyan]GPU (NVENC AV1)[/]"
                    : "[green]CPU (SVT-AV1)[/]";
                string hwName = item.UseGpu ? gpuName : cpuName;
                double? factor = TelemetryService.GetSpeedFactor(hwName, item.UseGpu, item.Quality);
                TimeSpan est = DecisionEngine.EstimateDuration(item.Info, item.UseGpu, item.Quality, factor);
                string estText = $"~ {est:hh\\:mm\\:ss}";
                string audioCodec = item.Info.AudioCodec;
                string qualityText = item.Quality == defaultQuality
                    ? $"{item.Quality} ({(int)item.Quality})"
                    : $"[yellow]{item.Quality} ({(int)item.Quality}) *[/]";

                totalDuration += item.Info.Duration;
                totalEst += est;

                table.AddRow(fileName, resolution, duration, engine, estText, audioCodec, qualityText);
            }

            if (tasks.Count > 1)
            {
                table.AddEmptyRow();
                table.AddRow(
                    $"[bold]TOTAL ({tasks.Count} files)[/]",
                    "",
                    $"[bold]{(int)totalDuration.TotalHours:D2}:{totalDuration:mm\\:ss}[/]",
                    "",
                    $"[bold]~ {(int)totalEst.TotalHours:D2}:{totalEst:mm\\:ss}[/]",
                    "",
                    ""
                );
            }

            // Draw to the console
            AnsiConsole.Write(table);
        }

        public static void ShowSummary(List<EncodeResult> results)
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .Title("[yellow]Compression Summary[/]");

            table.AddColumn("File");
            table.AddColumn("Original");
            table.AddColumn("Compressed");
            table.AddColumn("Saved");

            long totalOld = 0;
            long totalNew = 0;

            foreach (var res in results)
            {
                if (res.IsSkipped)
                {
                    table.AddRow(
                        res.FileName.EscapeMarkup(),
                        FormatSize(res.OldSize),
                        "[yellow]Skipped (Optimal)[/]",
                        "[dim]0.0 MB (0.0%)[/]"
                    );
                    continue;
                }

                if (!res.Success)
                {
                    table.AddRow(res.FileName.EscapeMarkup(), FormatSize(res.OldSize), "[red]Error[/]", "-");
                    continue;
                }

                totalOld += res.OldSize;
                totalNew += res.NewSize;

                long savedBytes = res.OldSize - res.NewSize;
                double savedPercent = res.OldSize > 0 ? (double)savedBytes / res.OldSize * 100 : 0;
                string color = savedBytes >= 0 ? "green" : "red";

                table.AddRow(
                    res.FileName.EscapeMarkup(),
                    FormatSize(res.OldSize),
                    FormatSize(res.NewSize),
                    $"[{color}]{FormatSize(savedBytes)} ({savedPercent:F1}%)[/]"
                );
            }

            // Add a summary line if there were more than one files
            if (results.Count > 1 && totalOld > 0)
            {
                long totalSaved = totalOld - totalNew;
                double totalPercent = (double)totalSaved / totalOld * 100;
                table.AddEmptyRow();
                table.AddRow(
                    "[bold]TOTAL[/]",
                    $"[bold]{FormatSize(totalOld)}[/]",
                    $"[bold]{FormatSize(totalNew)}[/]",
                    $"[bold green]{FormatSize(totalSaved)} ({totalPercent:F1}%)[/]"
                );
            }

            AnsiConsole.WriteLine();
            AnsiConsole.Write(table);
        }

        public static List<PlanItem> SelectToOverride(List<PlanItem> plan)
        {
            return AnsiConsole.Prompt(
                new MultiSelectionPrompt<PlanItem>()
                    .Title("Select files to [yellow]override quality[/] ([grey]Space to toggle, Enter to confirm[/]):")
                    .NotRequired() // Allows to press Enter without selecting anything
                    .InstructionsText("[grey](Press [blue]<space>[/] to select a file, [green]<enter>[/] to accept)[/]")
                    .UseConverter(item => $"{Path.GetFileName(item.Info.FilePath).EscapeMarkup()} [dim](Current: {item.Quality})[/]")
                    .AddChoices(plan));
        }

        private static string FormatSize(long bytes)
        {
            double mb = bytes / (1024.0 * 1024.0);
            return mb >= 1024 ? $"{mb / 1024.0:F2} GB" : $"{mb:F1} MB";
        }

        public static bool AskDeleteSource()
        {
            return AnsiConsole.Confirm(
                "Delete [red]source files[/] after successful compression?",
                defaultValue: false // Default is "No" to avoid accidentally pressing Enter
            );
        }

        public static string AskPostAction()
        {
            return AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("\nWhat would you like to do next?")
                    .AddChoices(
                    [
                        "Open output folder",
                        "Compress more files",
                        "Exit"
                    ]));
        }

        public static void OpenInExplorer(string filePath)
        {
            try
            {
                Process.Start("explorer.exe", $"/select,\"{filePath}\"");
            }
            catch { }
        }
    }

    public sealed class LabeledRemainingTimeColumn : ProgressColumn
    {
        public override IRenderable Render(RenderOptions options, ProgressTask task, TimeSpan deltaTime)
        {
            if (task.IsFinished)
                return new Markup("[grey]eta 00:00[/]");

            var remaining = task.State.Get<TimeSpan>("eta");

            if (remaining == TimeSpan.Zero && task.Value == 0)
                return new Markup("[grey]eta --:--[/]");

            if (remaining <= TimeSpan.FromSeconds(2))
                return new Markup("[yellow]finalizing...[/]");

            string timeText = remaining.TotalHours >= 1
                ? remaining.ToString(@"hh\:mm\:ss")
                : remaining.ToString(@"mm\:ss");

            return new Markup($"[grey]eta {timeText}[/]");
        }
    }
}