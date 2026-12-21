using FFMpegCore;

namespace v1ab.src
{
    public record VideoInfo(string FilePath, TimeSpan Duration, long SizeBytes, int Width, int Height, string AudioCodec);

    public class VideoAnalyzer
    {
        public static async Task<VideoInfo> AnalyzeAsync(string filePath)
        {
            var mediaInfo = await FFProbe.AnalyseAsync(filePath);
            var fileInfo = new FileInfo(filePath);
            int width = mediaInfo.PrimaryVideoStream?.Width ?? 1920;
            int height = mediaInfo.PrimaryVideoStream?.Height ?? 1080;
            string audioCodec = mediaInfo.PrimaryAudioStream?.CodecName?.ToLower() ?? "none";
            return new VideoInfo(filePath, mediaInfo.Duration, fileInfo.Length, width, height, audioCodec);
        }
    }
}