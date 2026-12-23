namespace v1ab.src
{
    public enum EncodeMode { Auto, SpeedGpu, QualityCpu }

    public enum QualityLevel { High = 95, Balanced = 92, Compact = 88 }

    public class DecisionEngine
    {
        // Threshold: if the video takes longer than 15 minutes to process on the CPU, switch to the GPU
        private static readonly TimeSpan MaxCpuTimeThreshold = TimeSpan.FromMinutes(15);

        public static bool ShouldUseGpu(VideoInfo video, EncodeMode mode, QualityLevel quality, double? learnedCpuFactor = null)
        {
            if (mode == EncodeMode.SpeedGpu) return true;
            if (mode == EncodeMode.QualityCpu) return false;

            return EstimateDuration(video, false, quality, learnedCpuFactor) > MaxCpuTimeThreshold;
        }

        public static TimeSpan EstimateDuration(VideoInfo video, bool useGpu, QualityLevel quality, double? learnedSpeedFactor = null)
        {
            long pixels = (long)video.Width * video.Height;
            // How many times is the frame larger than FullHD (for 4K the coefficient will be 4.0)
            double resMult = Math.Max(1.0, (double)pixels / (1920L * 1080L));
            double baseFactor = learnedSpeedFactor ?? (useGpu ? 0.45 : 1.15);
            double fpsMult = Math.Max(0.25, video.Fps / 60.0);

            TimeSpan estimatedDuration = useGpu
                ? TimeSpan.FromSeconds(30) + (video.Duration * baseFactor * resMult * fpsMult)
                : video.Duration * baseFactor * resMult * fpsMult;

            // Divide by zero protection for very short 1 second videos
            if (estimatedDuration.TotalSeconds < 5)
                estimatedDuration = TimeSpan.FromSeconds(5);

            if (learnedSpeedFactor != null)
                return estimatedDuration;

            return quality switch
            {
                QualityLevel.High => estimatedDuration,
                QualityLevel.Balanced => estimatedDuration * 0.85,
                QualityLevel.Compact => estimatedDuration * 0.7,
                _ => estimatedDuration
            };
        }
    }

    public class PlanItem(VideoInfo info, bool useGpu, QualityLevel quality)
    {
        public VideoInfo Info { get; } = info;
        public bool UseGpu { get; set; } = useGpu;
        public QualityLevel Quality { get; set; } = quality;
    }
}