using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Spectre.Console;

namespace v1ab.src
{
	public record EncodeResult(string FileName, long OldSize, long NewSize, bool Success, bool IsSkipped = false);

	public class EncoderRunner(string toolsDir)
	{
		private readonly string _toolsDir = toolsDir;

		public async Task<EncodeResult> RunAsync(VideoInfo info, string outputPath, bool useGpu, ProgressTask progressTask, string taskTitle, bool delSrc, QualityLevel quality, string hardwareName)
		{
			double? learnedFactor = TelemetryService.GetSpeedFactor(hardwareName, useGpu, quality);
			TimeSpan estimatedDuration = DecisionEngine.EstimateDuration(info, useGpu, quality, learnedFactor);

			// Start a background smooth timer with a cancel token
			using var cts = new CancellationTokenSource();
			DateTime? encodingStartTime = null;
			double lastRealPercent = 0;
			bool isFinalEncoding = false; // Flag that VMAF selection has ended and compression itself has begun
			double progressOffset = 0;
			int vmafScore = useGpu ? Math.Min((int) quality, 94) : (int) quality;
			string targetVmaf = $"--min-vmaf {vmafScore}";

            var smoothTimerTask = Task.Run(async () =>
			{
                TaskbarProgress.SetState(TaskbarState.Indeterminate);

                var stopwatch = Stopwatch.StartNew();
				while (!cts.Token.IsCancellationRequested)
				{
					double rawPercent = ((stopwatch.Elapsed.TotalSeconds / estimatedDuration.TotalSeconds) * 95.0) + progressOffset;

					// Smooth asymptotic slowdown after 90% up to 99.5% so the bar never hits a hard wall
					double smoothPercent = rawPercent <= 90.0
						? rawPercent
						: 90.0 + 9.5 * (1.0 - Math.Exp(-(rawPercent - 90.0) / 15.0));

					if (smoothPercent > progressTask.Value && progressTask.Value < 99.5)
					{
						progressTask.Value = Math.Min(99.5, smoothPercent);

						if (isFinalEncoding)
							TaskbarProgress.SetValue(progressTask.Value);
						else
							TaskbarProgress.SetState(TaskbarState.Indeterminate);
					}

					// Calculate honest ETA
					TimeSpan remaining;
					if (isFinalEncoding && encodingStartTime.HasValue && lastRealPercent >= 2.0)
					{
						// Estimate from actual encoding speed once we have at least 2% progress
						double encodeElapsed = (DateTime.UtcNow - encodingStartTime.Value).TotalSeconds;
						double totalEncodeEst = encodeElapsed * (100.0 / lastRealPercent);
						remaining = TimeSpan.FromSeconds(Math.Max(0, totalEncodeEst - encodeElapsed));
                    }
					else
					{
                        // Fall back to our self-learned total estimate
						remaining = estimatedDuration - stopwatch.Elapsed;
                    }

					progressTask.State.Update<TimeSpan>("eta", _ => remaining);

                    await Task.Delay(250, cts.Token);
				}
			}, cts.Token);

			string logPath = Path.Combine(AppContext.BaseDirectory, "latest.log");

			// Open the log file in Append mode, we will clear it when Program.cs starts
			using var logWriter = new StreamWriter(logPath, append: true, Encoding.UTF8) { AutoFlush = true };
			object logLock = new();

			logWriter.WriteLine($"=== START: {Path.GetFileName(info.FilePath)} ({DateTime.Now}) ===");

			var startInfo = new ProcessStartInfo
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8,
				WorkingDirectory = Path.GetTempPath(),
				CreateNoWindow = true
			};

			// Register the paths to all dependencies inside the tools folder
			string ffmpegDir = Path.Combine(_toolsDir, "ffmpeg");
			string abAv1Dir = Path.Combine(_toolsDir, "ab-av1");
			startInfo.EnvironmentVariables["PATH"] = $"{ffmpegDir};{abAv1Dir};" + Environment.GetEnvironmentVariable("PATH");
			bool transcodeAudio = NeedsAudioTranscode(info, outputPath);
			bool alreadyOptimal = false;

			string audioFlag = transcodeAudio ? "--acodec aac" : "";
			startInfo.FileName = Path.Combine(abAv1Dir, "ab-av1.exe");

			if (useGpu)
				startInfo.Arguments = $"auto-encode -i \"{info.FilePath}\" -o \"{outputPath}\" -e av1_nvenc --preset p6 {targetVmaf} --min-crf 22 {audioFlag} --enc map=-0:d? --max-encoded-percent 95".Trim();
			else
				startInfo.Arguments = $"auto-encode -i \"{info.FilePath}\" -o \"{outputPath}\" -e libsvtav1 --preset 8 {targetVmaf} --max-crf 63 {audioFlag} --enc map=-0:d? --max-encoded-percent 95".Trim();

			// Regex for searching numbers with a percentage, for example: "45%" or "45.5%"
			var percentRegex = new Regex(@"(\d+(?:\.\d+)?)%");

			void HandleOutput(string? line)
			{
				if (string.IsNullOrWhiteSpace(line)) return;

				// Write the raw line to latest.log
				lock (logLock)
				{
					logWriter.WriteLine(line);
				}

				if (line.Contains("Failed to find a suitable crf", StringComparison.OrdinalIgnoreCase))
					alreadyOptimal = true;

				var match = percentRegex.Match(line);
				if (match.Success && double.TryParse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out double percent))
				{
					encodingStartTime ??= DateTime.Now;
					if (isFinalEncoding)
					{
						progressTask.Description = $"[cyan]Encoding...[/] {taskTitle}";
						// Adjust the bar forward if real progress has overtaken our timer (but not higher than 99%)
						if (percent > progressTask.Value)
						{
							progressOffset += (percent - progressTask.Value);
							progressTask.Value = Math.Min(99.0, percent);
							TaskbarProgress.SetValue(progressTask.Value);
						}
						lastRealPercent = percent;
					}
				}
				else if (line.Contains("encoding sample", StringComparison.OrdinalIgnoreCase))
				{
					progressTask.Description = $"[yellow]Quality selection (VMAF)...[/] {taskTitle}";
				}
				else if (line.Contains("encoding", StringComparison.OrdinalIgnoreCase) &&
					!line.Contains("sample", StringComparison.OrdinalIgnoreCase))
				{
					// ab-av1 moved from samples to final compression of the entire file
					isFinalEncoding = true;
					encodingStartTime = DateTime.Now;
					progressTask.Description = $"[cyan]Encoding...[/] {taskTitle}";
				}
			}

			using var process = new Process { StartInfo = startInfo };
			process.OutputDataReceived += (_, e) => HandleOutput(e.Data);
			process.ErrorDataReceived += (_, e) => HandleOutput(e.Data);

			var totalStopwatch = Stopwatch.StartNew();
			process.Start();
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			await process.WaitForExitAsync();
			totalStopwatch.Stop();

			cts.Cancel(); // Stop the smooth timer
			try { await smoothTimerTask; } catch (OperationCanceledException) {}

			bool success = process.ExitCode == 0 && File.Exists(outputPath);

			progressTask.StopTask();
			logWriter.WriteLine($"=== END (ExitCode: {process.ExitCode}) ===\n");

			long newSize = success ? new FileInfo(outputPath).Length : 0;

			if (success)
			{
				progressTask.Value = 100;
				progressTask.Description = $"[green]Done![/] {taskTitle}";
				TaskbarProgress.SetValue(100);
				TelemetryService.RecordSample(info, hardwareName, useGpu, quality, totalStopwatch.Elapsed.TotalSeconds);
				progressTask.State.Update<TimeSpan>("eta", _ => TimeSpan.Zero);
			}
			else if (alreadyOptimal)
			{
				progressTask.Value = 100;
				progressTask.Description = $"[yellow]Skipped (Optimal)[/] {taskTitle}";
				TaskbarProgress.SetState(TaskbarState.Paused);
                progressTask.State.Update<TimeSpan>("eta", _ => TimeSpan.Zero);
            }
			else
			{
				progressTask.Description = $"[red]Failed![/] {taskTitle}";
				TaskbarProgress.SetState(TaskbarState.Error);
                progressTask.State.Update<TimeSpan>("eta", _ => TimeSpan.Zero);
            }

			if (success && newSize > 0 && delSrc)
			{
				try
				{
					// Delete the source file
					File.Delete(info.FilePath);

					// We collect the original name, but with a new extension (.mp4 or .mkv)
					string targetPath = Path.Combine(
						Path.GetDirectoryName(info.FilePath)!,
						Path.GetFileNameWithoutExtension(info.FilePath) + Path.GetExtension(outputPath)
					);

					// Rename the _compressed file to a clean name
					File.Move(outputPath, targetPath, overwrite: true);
				}
				catch (Exception ex)
				{
					logWriter.WriteLine($"Warning: Could not delete/rename original file: {ex.Message}");
				}
			}

			return new EncodeResult(Path.GetFileName(info.FilePath), info.SizeBytes, newSize, success, alreadyOptimal);
		}

		private static bool NeedsAudioTranscode(VideoInfo info, string outputPath)
		{
			// If .mkv is selected, any sound can fit into it without compression
			if (!outputPath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
				return false;

			// If there is no sound in the video at all, there is nothing to compress
			if (info.AudioCodec == "none")
				return false;

			// Whitelist of codecs that are safe to copy to .mp4
			string[] mp4CompatibleCodecs = ["aac", "mp3", "ac3", "eac3", "opus"];

			// If the codec is NOT from the white list, you need to compress it to AAC
			return !mp4CompatibleCodecs.Contains(info.AudioCodec);
		}
	}
}