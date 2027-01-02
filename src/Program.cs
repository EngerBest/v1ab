using Spectre.Console;
using FFMpegCore;
using System.Text;

namespace v1ab.Src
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

            if (AppConfig.Current.ContextMenuAdded == null)
            {
                var panel = new Panel(
                    "v1ab can add a new item to the Windows context menu:\n" +
                    "“Compress with v1ab”, it will allow you to compress files without\n" +
                    "dragging them to the program shortcut.")
                    .Header("[yellow]Context Menu Item[/]")
                    .HeaderAlignment(Justify.Center)
                    .Border(BoxBorder.Rounded);

                AnsiConsole.Write(panel);
                bool answer = AnsiConsole.Confirm("Add new item to context menu?", defaultValue: true);
                if (answer == true)
                {
                    ContextMenuService.Install();
                    AppConfig.Current.ContextMenuAdded = true;
                }
                else AppConfig.Current.ContextMenuAdded = false;
                AppConfig.Save();
                AnsiConsole.Clear();
            }

            // Automatic change of registry path (for those cases when the user has changed the path to the program)
            if (AppConfig.Current.ContextMenuAdded == true) ContextMenuService.Install();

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
}