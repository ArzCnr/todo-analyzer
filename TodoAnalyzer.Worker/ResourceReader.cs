using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Worker;

// Ekran kartı ve Ollama ile ilgili anlık kaynak bilgilerini okur.
// Bir okuma başarısız olursa program durmaz; ilgili değer boş (null) döner.
public class ResourceReader
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<ResourceReader> _logger;

    public ResourceReader(
        HttpClient httpClient,
        IOptions<OllamaOptions> ollamaOptions,
        ILogger<ResourceReader> logger)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri(ollamaOptions.Value.BaseUrl);
        _httpClient.Timeout = TimeSpan.FromSeconds(5);
        _logger = logger;
    }

    // 1) Ekran kartı: nvidia-smi programını çalıştırıp çıktısını okur.
    //    Örnek çıktı: "6360, 8151, 95"  (kullanılan MB, toplam MB, kullanım %)
    public GpuReading ReadGpu()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-gpu=memory.used,memory.total,utilization.gpu --format=csv,noheader,nounits",
                RedirectStandardOutput = true,   // çıktıyı ekrana değil bize ver
                UseShellExecute = false,
                CreateNoWindow = true            // ekranda pencere açılmasın
            };

            using var process = Process.Start(startInfo)!;

            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);

            // İlk satırı virgüllerden ayır: ["6360", " 8151", " 95"]
            string firstLine = output.Split('\n')[0];
            string[] parts = firstLine.Split(',');

            return new GpuReading(
                UsedMb: int.Parse(parts[0].Trim()),
                TotalMb: int.Parse(parts[1].Trim()),
                UtilizationPercent: int.Parse(parts[2].Trim()));
        }
        catch (Exception ex)
        {
            _logger.LogDebug("nvidia-smi okunamadı: {Message}", ex.Message);
            return new GpuReading(null, null, null);
        }
    }

    // 2) Ollama'ya "bellekte hangi modeller var?" diye sorar (/api/ps).
    public async Task<OllamaModelsReading> ReadOllamaModelsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await _httpClient.GetFromJsonAsync<PsResponse>(
                "api/ps",
                cancellationToken);

            var models = response?.Models ?? new List<PsModel>();

            if (models.Count == 0)
            {
                return new OllamaModelsReading(null, null);
            }

            string names = string.Join(",", models.Select(m => m.Name));
            long totalVramBytes = models.Sum(m => m.Size_Vram);

            return new OllamaModelsReading(
                LoadedModels: names,
                VramMb: (int)(totalVramBytes / 1024 / 1024));   // bayt -> MB
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug("Ollama /api/ps okunamadı: {Message}", ex.Message);
            return new OllamaModelsReading(null, null);
        }
    }

    // 3) Ollama'nın kullandığı sistem belleği (RAM).
    //    "ollama" sunucu süreci + modeli çalıştıran "llama-server" süreci toplanır.
    public int? ReadOllamaRamMb()
    {
        try
        {
            long totalBytes = 0;

            foreach (string name in new[] { "ollama", "llama-server" })
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    totalBytes += process.WorkingSet64;
                    process.Dispose();
                }
            }

            return totalBytes == 0 ? null : (int)(totalBytes / 1024 / 1024);
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Ollama RAM okunamadı: {Message}", ex.Message);
            return null;
        }
    }

    // Ollama /api/ps cevabının yalnızca ihtiyaç duyduğumuz kısmı.
    private class PsResponse
    {
        public List<PsModel> Models { get; set; } = new();
    }

    private class PsModel
    {
        public string Name { get; set; } = "";

        // JSON'daki adı "size_vram"; büyük/küçük harf duyarsız eşleşir.
        public long Size_Vram { get; set; }
    }
}

// Okuma sonuçları. record = yalnızca veri taşıyan kısa sınıf.
public record GpuReading(int? UsedMb, int? TotalMb, int? UtilizationPercent);

public record OllamaModelsReading(string? LoadedModels, int? VramMb);
