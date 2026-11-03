
namespace TodoAnalyzer.Core.Services
{
    public static class DirectoryCleaner
    {
        private const int MaxAttempts = 3;

        // Git, Windows'ta .git/objects altındaki dosyaları salt okunur oluşturur.
        // Directory.Delete bu dosyalarda UnauthorizedAccessException fırlattığı için
        // silmeden önce öznitelikler normale çekilir.
        public static bool TryDeleteDirectory(string directoryPath)
        {
            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                try
                {
                    if (!Directory.Exists(directoryPath))
                    {
                        return true;
                    }

                    ClearReadOnlyAttributes(directoryPath);
                    Directory.Delete(directoryPath, recursive: true);

                    return !Directory.Exists(directoryPath);
                }
                catch (Exception ex) when (
                    ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt < MaxAttempts)
                    {
                        // Git veya antivirüs dosyayı kısa süreliğine kilitliyor olabilir.
                        Thread.Sleep(500 * attempt);
                        continue;
                    }

                    Console.WriteLine(
                        $"Klasör silinemedi: {directoryPath}");
                    Console.WriteLine($"Hata türü: {ex.GetType().FullName}");
                    Console.WriteLine($"Hata mesajı: {ex.Message}");
                }
            }

            return false;
        }

        // Temp klasörünün içindekileri siler, klasörün kendisini korur.
        public static void CleanDirectoryContents(string directoryPath)
        {
            if (!Directory.Exists(directoryPath))
            {
                return;
            }

            foreach (var subDirectory in Directory.GetDirectories(directoryPath))
            {
                TryDeleteDirectory(subDirectory);
            }

            foreach (var file in Directory.GetFiles(directoryPath))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                }
                catch (Exception ex) when (
                    ex is IOException or UnauthorizedAccessException)
                {
                    Console.WriteLine($"Dosya silinemedi: {file}");
                }
            }
        }

        private static void ClearReadOnlyAttributes(string directoryPath)
        {
            foreach (var file in Directory.EnumerateFiles(
                         directoryPath, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            foreach (var directory in Directory.EnumerateDirectories(
                         directoryPath, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(directory, FileAttributes.Directory);
            }
        }
    }
}
