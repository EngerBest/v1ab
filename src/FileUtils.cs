namespace v1ab.src
{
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
}