using Spectre.Console;
using FFMpegCore;
using System.Text;

namespace v1ab
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;

            await AutoUpdater.UpdateAsync(args);

            // Set up paths to ffmpeg/ffprobe
            string toolsPath = Path.Combine(AppContext.BaseDirectory, "tools");
            GlobalFFOptions.Configure(new FFOptions { BinaryFolder = Path.Combine(toolsPath, "ffmpeg") });

            // Collect a list of files from args (or ask for a path)
            List<string> filesToProcess = FileUtils.GetFilesFromArgs(args);

            if (filesToProcess.Count == 0)
            {
                AnsiConsole.MarkupLine("[red]No video files found![/] Press any key to exit... ");
                Console.ReadKey();
                return;
            }

            List<(VideoInfo Info, bool UseGpu)> plan = [];

            // Ask the user the operating mode through a beautiful menu
            EncodeMode selectedMode = MenuUtils.AskUserForMode();
            string outputExt = MenuUtils.AskUserForFormat();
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

                // Deciding: video card or processor
                bool useGpu = DecisionEngine.ShouldUseGpu(info, selectedMode);

                plan.Add((info, useGpu));
            }

            // Show the user a summary table BEFORE encoding starts
            MenuUtils.ShowPlan(plan);

            Console.Write("Press any key to continue... "); Console.ReadKey();

            List<EncodeResult> results = [];

            await AnsiConsole.Progress()
                .Columns(
                [
                    new TaskDescriptionColumn() { Alignment = Justify.Left }, // File name
                    new ProgressBarColumn(),                                  // The progress bar itself
                    new PercentageColumn(),                                   // Percentage (0% - 100%)
                    new ElapsedTimeColumn(),                                  // How much time has passed
                    new SpinnerColumn()                                       // Beautiful spinning indicator
                ])
                .StartAsync(async ctx =>
                {

                    foreach (var (info, useGpu) in plan)
                    {
                        string fileName = Path.GetFileName(info.FilePath).EscapeMarkup();
                        string modeTag = useGpu ? "[cyan]GPU[/]" : "[green]CPU[/]";

                        // Create a progress bar line for the current file
                        var task = ctx.AddTask($"{modeTag} {fileName}");

                        string outFile = Path.Combine(
                            Path.GetDirectoryName(info.FilePath)!,
                            Path.GetFileNameWithoutExtension(info.FilePath) + "_compressed" + outputExt
                        );

                        var res = await runner.RunAsync(info, outFile, useGpu, task, task.Description, deleteSrc);
                        results.Add(res);
                    }

                });

            MenuUtils.ShowSummary(results);

            Console.Write("Done! Press any key..."); Console.ReadKey();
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
        public static EncodeMode AskUserForMode()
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

        public static string AskUserForFormat()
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

        public static void ShowPlan(List<(VideoInfo Info, bool UseGpu)> tasks)
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .Title("[yellow]File Processing Plan[/]");

            // Add columns
            table.AddColumn("File");
            table.AddColumn("Resolution");
            table.AddColumn("Duration");
            table.AddColumn("Engine");
            table.AddColumn("Audio Codec");

            // Fill in the lines
            foreach (var (info, useGpu) in tasks)
            {
                string fileName = Path.GetFileName(info.FilePath).EscapeMarkup();
                string resolution = $"{info.Width}x{info.Height}";
                string duration = info.Duration.ToString(@"hh\:mm\:ss");
                string engine = useGpu
                    ? "[cyan]GPU (NVENC AV1)[/]"
                    : "[green]CPU (SVT-AV1)[/]";
                string audioCodec = info.AudioCodec;

                table.AddRow(fileName, resolution, duration, engine, audioCodec);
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
    }
}