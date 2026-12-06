namespace v1ab
{
    public enum EncodeMode { Auto, SpeedGpu, QualityCpu }

    public class DecisionEngine
    {
        // Threshold: if the video takes longer than 15 minutes to process on the CPU, switch to the GPU
        private static readonly TimeSpan MaxCpuTimeThreshold = TimeSpan.FromMinutes(15);

        public static bool ShouldUseGpu(VideoInfo video, EncodeMode mode)
        {
            if (mode == EncodeMode.SpeedGpu) return true;
            if (mode == EncodeMode.QualityCpu) return false;

            return EstimateDuration(video, false) > MaxCpuTimeThreshold;
        }

        public static TimeSpan EstimateDuration(VideoInfo video, bool useGpu)
        {
            long pixels = (long)video.Width * video.Height;
            // How many times is the frame larger than FullHD (for 4K the coefficient will be 4.0)
            double resMult = Math.Max(1.0, (double)pixels / (1920L * 1080L));

            TimeSpan estimatedDuration = useGpu
                ? TimeSpan.FromSeconds(30) + (video.Duration * 0.45 * resMult)
                : video.Duration * 1.15 * resMult;

            // Divide by zero protection for very short 1 second videos
            if (estimatedDuration.TotalSeconds < 5)
                estimatedDuration = TimeSpan.FromSeconds(5);

            return estimatedDuration;
        }
    }
}