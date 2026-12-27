using Spectre.Console;
using Spectre.Console.Rendering;
using FFMpegCore;
using System.Text;
using System.Diagnostics;

namespace v1ab.src
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;

            await AutoUpdater.UpdateAsync(args);
            AppConfig.Load();
            TelemetryService.LoadCache();
            await TelemetryService.SyncWeightsAsync();

            string cpuName = VideoAnalyzer.GetCpuName();
            string gpuName = VideoAnalyzer.GetGpuName();

            if (AppConfig.Current.AllowTelemetry == null)
            {
                var panel = new Panel(
                    "v1ab can share anonymous performance metrics to improve encoding time estimates for everyone.\n" +
                    "[grey]• Collected data (4 values only): CPU/GPU model, engine (CPU/GPU), quality preset, and speed factor.\n" +
                    "• No file names, paths, or personal data are ever collected.[/]")
                    .Header("[yellow]Anonymous Telemetry (One-time setup)[/]")
                    .HeaderAlignment(Justify.Center)
                    .Border(BoxBorder.Rounded);

                AnsiConsole.Write(panel);
                AppConfig.Current.AllowTelemetry = AnsiConsole.Confirm("Allow sharing anonymous speed metrics?", defaultValue: false);
                AppConfig.Save();
                AnsiConsole.Clear();
            }

            // Set up paths to ffmpeg/ffprobe
            string toolsPath = Path.Combine(AppContext.BaseDirectory, "tools");
            GlobalFFOptions.Configure(new FFOptions { BinaryFolder = Path.Combine(toolsPath, "ffmpeg") });

            while (true)
            {
                // Collect a list of files from args (or ask for a path)
                List<string> filesToProcess = FileUtils.GetFilesFromArgs(args);

                if (filesToProcess.Count == 0)
                {
                    AnsiConsole.MarkupLine("[red]No video files found![/] Press any key to exit... ");
                    Console.ReadKey();
                    return;
                }

                List<PlanItem> plan = [];

                // Ask the user the operating mode through a beautiful menu
                EncodeMode selectedMode = MenuUtils.AskMode();
                QualityLevel qualityLevel = MenuUtils.AskQuality();
                string outputExt = MenuUtils.AskFormat();
                bool deleteSrc = MenuUtils.AskDeleteSource();
                AnsiConsole.Clear();

                // Loop through each found file
                var runner = new EncoderRunner(toolsPath);

                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "latest.log"), string.Empty);

                // First cycle: ONLY collect information and fill out the plan
                foreach (var file in filesToProcess)
                {
                    // Analyze the file (duration + resolution)
                    VideoInfo info = await VideoAnalyzer.AnalyzeAsync(file);

                    double? cpuFactor = TelemetryService.GetSpeedFactor(cpuName, false, qualityLevel);
                    // Deciding: video card or processor
                    bool useGpu = DecisionEngine.ShouldUseGpu(info, selectedMode, qualityLevel, cpuFactor);

                    plan.Add(new PlanItem(info, useGpu, qualityLevel));
                }

                // Show the user a summary table BEFORE encoding starts
                MenuUtils.ShowPlan(plan, qualityLevel, cpuName, gpuName);

                while (AnsiConsole.Confirm("Do you want to [yellow]override quality[/] for specific files?", defaultValue: false))
                {
                    var selectedItems = MenuUtils.SelectToOverride(plan);

                    if (selectedItems.Count > 0)
                    {
                        QualityLevel newQuality = MenuUtils.AskQuality();

                        foreach (var item in selectedItems)
                        {
                            item.Quality = newQuality;
                            double? cpuFactor = TelemetryService.GetSpeedFactor(cpuName, false, newQuality);
                            // Recalculate the GPU/CPU selection, since compression time depends on the new quality!
                            item.UseGpu = DecisionEngine.ShouldUseGpu(item.Info, selectedMode, newQuality, cpuFactor);
                        }
                    }

                    AnsiConsole.Clear();
                    MenuUtils.ShowPlan(plan, qualityLevel, cpuName, gpuName);
                }

                List<EncodeResult> results = [];

                await AnsiConsole.Progress()
                    .Columns(
                    [
                        new TaskDescriptionColumn() { Alignment = Justify.Left }, // File name
                        new ProgressBarColumn(),                                  // The progress bar itself
                        new PercentageColumn(),                                   // Percentage (0% - 100%)
                        new ElapsedTimeColumn(),                                  // How much time has passed
                        new LabeledRemainingTimeColumn(), // <-- Built-in calculation of the remaining time (00:02:15)
                        new SpinnerColumn()                                       // Beautiful spinning indicator
                    ])
                    .StartAsync(async ctx =>
                    {

                        foreach (var item in plan)
                        {
                            string fileName = Path.GetFileName(item.Info.FilePath).EscapeMarkup();
                            string modeTag = item.UseGpu ? "[cyan]GPU[/]" : "[green]CPU[/]";

                            // Create a progress bar line for the current file
                            var task = ctx.AddTask($"{modeTag} {fileName}");

                            string outFile = Path.Combine(
                                Path.GetDirectoryName(item.Info.FilePath)!,
                                Path.GetFileNameWithoutExtension(item.Info.FilePath) + "_compressed" + outputExt
                            );

                            string hwName = item.UseGpu ? gpuName : cpuName;
                            var res = await runner.RunAsync(item.Info, outFile, item.UseGpu, task, task.Description, deleteSrc, item.Quality, hwName);
                            results.Add(res);
                        }

                    });

                if (results.Any(r => !r.Success && !r.IsSkipped))
                    TaskbarProgress.SetState(TaskbarState.Error);
                else if (results.All(r => r.IsSkipped))
                    TaskbarProgress.SetState(TaskbarState.Paused);
                else
                    TaskbarProgress.SetValue(100);

                MenuUtils.ShowSummary(results);

                if (AppConfig.Current.AllowTelemetry == true && TelemetryService.HasPendingData)
                    await TelemetryService.SendPendingAsync();

                bool compressMore = false;
                while (!compressMore)
                {
                    while (Console.KeyAvailable)
                        Console.ReadKey(intercept: true);

                    string action = MenuUtils.AskPostAction();

                    switch (action)
                    {
                        case "Open output folder":
                            {
                                string firstSrc = plan[0].Info.FilePath;
                                string compressedPath = deleteSrc
                                    ? Path.ChangeExtension(firstSrc, outputExt)
                                    : Path.Combine(
                                        Path.GetDirectoryName(firstSrc)!,
                                        Path.GetFileNameWithoutExtension(firstSrc) + "_compressed" + outputExt);

                                MenuUtils.OpenInExplorer(File.Exists(compressedPath) ? compressedPath : firstSrc);
                                break;
                            }
                        case "Compress more files":
                            {
                                args = [];
                                TaskbarProgress.Reset();
                                AnsiConsole.Clear();
                                compressMore = true;
                                break;
                            }
                        case "Exit":
                            {
                                TaskbarProgress.Reset();
                                return;
                            }
                    }
                }
            }
        }
    }

    public static class FileUtils
    {
        public static List<string> GetFilesFromArgs(string[] args)
        {
            List<string> result = [];

            AddFiles(args, result);

            if (result.Count == 0)
            {
                Console.Write("Enter the file path: ");
                string[] userPath = [(Console.ReadLine() ?? "").Trim('"')];

                AddFiles(userPath, result);

                Console.Clear();
            }

            return result;
        }

        private static void AddFiles(string[] input, List<string> output)
        {
            string[] videoExts = [".mp4", ".mkv", ".mov", ".avi", ".webm"];

            foreach (var path in input)
            {
                if (Directory.Exists(path))
                {
                    string[] dirFiles = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories);

                    foreach (string file in dirFiles)
                        if (IsValidVideo(file, videoExts))
                            output.Add(file);
                }
                else if (File.Exists(path) && IsValidVideo(path, videoExts))
                    output.Add(path);
            }
        }

        private static bool IsValidVideo(string filePath, string[] videoExts)
        {
            string ext = Path.GetExtension(filePath).ToLower();
            string nameNoExt = Path.GetFileNameWithoutExtension(filePath);

            return videoExts.Contains(ext) && !nameNoExt.EndsWith("_compressed", StringComparison.OrdinalIgnoreCase);
        }
    }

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
                string estText = $"~{est:hh\\:mm\\:ss}";
                string audioCodec = item.Info.AudioCodec;
                string qualityText = item.Quality == defaultQuality
                    ? $"{item.Quality} ({(int)item.Quality})"
                    : $"[yellow]{item.Quality} ({(int)item.Quality}) *[/]";

                table.AddRow(fileName, resolution, duration, engine, estText, audioCodec, qualityText);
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
                double savedPercent = res.OldSize > 0 ? (double) savedBytes / res.OldSize * 100 : 0;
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
                double totalPercent = (double) totalSaved / totalOld * 100;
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