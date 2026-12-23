using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace v1ab.src
{
    public class WeightRecord
    {
        [JsonPropertyName("hardware")]
        public string Hardware { get; set; } = "";

        [JsonPropertyName("engine")]
        public string Engine { get; set; } = "";

        [JsonPropertyName("quality")]
        public string Quality { get; set; } = "";

        [JsonPropertyName("speed_factor")]
        public double SpeedFactor { get; set; }

        [JsonPropertyName("samples_count")]
        public int SamplesCount { get; set; }
    }

    public class TelemetryPayload
    {
        [JsonPropertyName("hardware")]
        public string Hardware { get; set; } = "";

        [JsonPropertyName("engine")]
        public string Engine { get; set; } = "";

        [JsonPropertyName("quality")]
        public string Quality { get; set; } = "";

        [JsonPropertyName("observedFactor")]
        public double ObservedFactor { get; set; }
    }

    public static class TelemetryService
    {
        private const string WorkerBaseUrl = "https://v1ab-telemetry.markerindanger.workers.dev";
        private static readonly string CachePath = Path.Combine(AppContext.BaseDirectory, "weights_cache.json");
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

        private static List<WeightRecord> _weights = [];
        private static readonly List<TelemetryPayload> _pendingPayloads = [];

        public static void LoadCache()
        {
            if (File.Exists(CachePath))
            {
                try
                {
                    _weights = JsonSerializer.Deserialize<List<WeightRecord>>(File.ReadAllText(CachePath)) ?? [];
                }
                catch { }
            }
        }

        private static void SaveCache()
        {
            try
            {
                File.WriteAllText(CachePath, JsonSerializer.Serialize(_weights, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        public static double? GetSpeedFactor(string hardware, bool useGpu, QualityLevel qualityLevel)
        {
            string engine = useGpu ? "GPU" : "CPU";
            string quality = qualityLevel.ToString();

            var record = _weights.FirstOrDefault(w =>
                w.Hardware.Equals(hardware, StringComparison.OrdinalIgnoreCase) &&
                w.Engine.Equals(engine, StringComparison.OrdinalIgnoreCase) &&
                w.Quality.Equals(quality, StringComparison.OrdinalIgnoreCase));

            return record?.SpeedFactor;
        }

        public static async Task SyncWeightsAsync()
        {
            try
            {
                string json = await Http.GetStringAsync($"{WorkerBaseUrl}/weights");
                var remoteWeights = JsonSerializer.Deserialize<List<WeightRecord>>(json);

                if (remoteWeights != null && remoteWeights.Count > 0)
                {
                    _weights = remoteWeights;
                    SaveCache();
                }
            }
            catch { /* Ignore network errors and fall back to local cache */ }
        }

        public static void RecordSample(VideoInfo video, string hardware, bool useGpu, QualityLevel qualityLevel, double actualSeconds)
        {
            long pixels = (long)video.Width * video.Height;
            double resMult = Math.Max(1.0, (double)pixels / (1920L * 1080L));
            double fpsMult = Math.Max(0.25, video.Fps / 60.0);

            // Subtract ~30s VMAF sampling overhead for GPU so the formula matches DecisionEngine
            double netSeconds = useGpu ? Math.Max(1.0, actualSeconds - 30.0) : actualSeconds;
            double denominator = video.Duration.TotalSeconds * resMult * fpsMult;

            if (denominator <= 0) return;
            double observedFactor = netSeconds / denominator;

            // Ignore outliers (e.g., PC went to sleep mid-encode)
            if (observedFactor <= 0.01 || observedFactor >= 50.0) return;

            string engine = useGpu ? "GPU" : "CPU";
            string quality = qualityLevel.ToString();

            var existing = _weights.FirstOrDefault(w =>
                w.Hardware.Equals(hardware, StringComparison.OrdinalIgnoreCase) &&
                w.Engine.Equals(engine, StringComparison.OrdinalIgnoreCase) &&
                w.Quality.Equals(quality, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                int weight = Math.Min(existing.SamplesCount, 50);
                existing.SpeedFactor = ((existing.SpeedFactor * weight) + observedFactor) / (weight + 1);
                existing.SamplesCount++;
            }
            else
            {
                _weights.Add(new WeightRecord
                {
                    Hardware = hardware,
                    Engine = engine,
                    Quality = quality,
                    SpeedFactor = observedFactor,
                    SamplesCount = 1
                });
            }

            SaveCache();

            _pendingPayloads.Add(new TelemetryPayload
            {
                Hardware = hardware,
                Engine = engine,
                Quality = quality,
                ObservedFactor = Math.Round(observedFactor, 4)
            });
        }

        public static bool HasPendingData => _pendingPayloads.Count > 0;

        public static async Task<bool> SendPendingAsync()
        {
            try
            {
                foreach (var payload in _pendingPayloads)
                {
                    var response = await Http.PostAsJsonAsync($"{WorkerBaseUrl}/telemetry", payload);
                    response.EnsureSuccessStatusCode();
                }
                _pendingPayloads.Clear(); return true;
            }
            catch { return false; }
        }
    }
}