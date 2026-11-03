
using System.Text.Json;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services
{
    public class DatasetManifestService
    {
        private readonly string _manifestPath;

        private readonly JsonSerializerOptions _jsonOptions =
            new() { WriteIndented = true };

        public DatasetManifestService(IOptions<DatasetOptions> datasetOptions)
        {
            _manifestPath = Path.Combine(
                datasetOptions.Value.RootPath,
                "dataset_manifest.json");
        }

        public async Task<DatasetManifest> LoadAsync(
            CancellationToken cancellationToken = default)
        {
            if (!File.Exists(_manifestPath))
            {
                return new DatasetManifest
                {
                    CreatedAtUtc = DateTime.UtcNow
                };
            }

            var json = await File.ReadAllTextAsync(
                _manifestPath,
                cancellationToken);

            return JsonSerializer.Deserialize<DatasetManifest>(
                       json,
                       _jsonOptions)
                   ?? new DatasetManifest
                   {
                       CreatedAtUtc = DateTime.UtcNow
                   };
        }

        public async Task SaveAsync(
            DatasetManifest manifest,
            CancellationToken cancellationToken = default)
        {
            var directory = Path.GetDirectoryName(_manifestPath)!;
            Directory.CreateDirectory(directory);

            manifest.SelectedProjectCount = manifest.Projects.Count;

            var json = JsonSerializer.Serialize(
                manifest,
                _jsonOptions);

            await File.WriteAllTextAsync(
                _manifestPath,
                json,
                cancellationToken);
        }
    }
}
