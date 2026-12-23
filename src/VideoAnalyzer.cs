using FFMpegCore;
using Microsoft.Win32;

namespace v1ab.src
{
    public record VideoInfo(string FilePath, TimeSpan Duration, long SizeBytes, int Width, int Height, string AudioCodec, double Fps);

    public class VideoAnalyzer
    {
        public static async Task<VideoInfo> AnalyzeAsync(string filePath)
        {
            var mediaInfo = await FFProbe.AnalyseAsync(filePath);
            var fileInfo = new FileInfo(filePath);
            int width = mediaInfo.PrimaryVideoStream?.Width ?? 1920;
            int height = mediaInfo.PrimaryVideoStream?.Height ?? 1080;
            string audioCodec = mediaInfo.PrimaryAudioStream?.CodecName?.ToLower() ?? "none";
            double fps = (mediaInfo.PrimaryVideoStream?.AverageFrameRate <= 0 ? 60 : mediaInfo.PrimaryVideoStream?.AverageFrameRate) ?? 60;
            return new VideoInfo(filePath, mediaInfo.Duration, fileInfo.Length, width, height, audioCodec, fps);
        }

        public static string GetCpuName()
        {
            if (!OperatingSystem.IsWindows())
                return "Unknown CPU";

            const string path = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0";
            try
            {
                string? name = Registry.GetValue(path, "ProcessorNameString", null)?.ToString()?.Trim();
                return string.IsNullOrWhiteSpace(name) ? "Unknown CPU" : name;
            }
            catch { return "Unknown CPU"; }
        }

        public static string GetGpuName()
        {
            if (!OperatingSystem.IsWindows())
                return "Unknown GPU";

            const string basePath = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            string? fallbackGpu = null;

            try
            {
                for (int i = 0; i < 4; i++)
                {
                    string subKey = $"{basePath}\\{i:D4}";
                    string? desc = Registry.GetValue(subKey, "DriverDesc", null)?.ToString()?.Trim();

                    if (string.IsNullOrWhiteSpace(desc))
                        continue;

                    // Prioritize NVIDIA GPUs since NVENC is our hardware target
                    if (desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                        return desc;

                    fallbackGpu ??= desc;
                }
            }
            catch { }

            return fallbackGpu ?? "Unknown GPU";
        }
    }
}