using System.Text.Json;

namespace v1ab.Src
{
    public class ConfigData
    {
        // null = user hasn't been asked yet; true = allowed; false = declined
        public bool? AllowTelemetry { get; set; } = null;

        public bool? ContextMenuAdded { get; set; } = null;
    }

    public static class AppConfig
    {
        private static readonly string ConfigPath = Path.Combine(AppContext.BaseDirectory, "config.json");
        public static ConfigData Current { get; private set; } = new();

        public static void Load()
        {
            if (!File.Exists(ConfigPath)) return;
            try
            {
                Current = JsonSerializer.Deserialize<ConfigData>(File.ReadAllText(ConfigPath)) ?? new ConfigData();
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                File.WriteAllText(ConfigPath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }
}