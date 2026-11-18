
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services
{
    // IResourceSampleStore'un SQLite uygulaması.
    // Değerlendirme sonuçlarıyla aynı dosyada tutulur: ThesisData/llm_evaluations.db
    public class SqliteResourceSampleStore : IResourceSampleStore
    {
        private readonly string _connectionString;

        public SqliteResourceSampleStore(IOptions<DatasetOptions> datasetOptions)
        {
            var databasePath = Path.Combine(
                datasetOptions.Value.RootPath,
                "llm_evaluations.db");

            Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);

            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                DefaultTimeout = 30
            }.ToString();

            EnsureCreated();
        }

        public async Task SaveAsync(
            ResourceSample sample,
            CancellationToken cancellationToken = default)
        {
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                """
                INSERT INTO ResourceSamples (
                    JobId, SampledAtUtc, CurrentModel, LoadedModels,
                    GpuMemoryUsedMb, GpuMemoryTotalMb, GpuUtilizationPercent,
                    ModelVramMb, OllamaRamMb)
                VALUES (
                    $jobId, $sampledAtUtc, $currentModel, $loadedModels,
                    $gpuMemoryUsedMb, $gpuMemoryTotalMb, $gpuUtilizationPercent,
                    $modelVramMb, $ollamaRamMb);
                """;

            command.Parameters.AddWithValue("$jobId", sample.JobId);
            command.Parameters.AddWithValue(
                "$sampledAtUtc",
                sample.SampledAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$currentModel", DbValue(sample.CurrentModel));
            command.Parameters.AddWithValue("$loadedModels", DbValue(sample.LoadedModels));
            command.Parameters.AddWithValue("$gpuMemoryUsedMb", DbValue(sample.GpuMemoryUsedMb));
            command.Parameters.AddWithValue("$gpuMemoryTotalMb", DbValue(sample.GpuMemoryTotalMb));
            command.Parameters.AddWithValue("$gpuUtilizationPercent", DbValue(sample.GpuUtilizationPercent));
            command.Parameters.AddWithValue("$modelVramMb", DbValue(sample.ModelVramMb));
            command.Parameters.AddWithValue("$ollamaRamMb", DbValue(sample.OllamaRamMb));

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        // Tablo yoksa oluşturur. Depo ilk oluşturulduğunda çalışır.
        private void EnsureCreated()
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText =
                """
                PRAGMA journal_mode = WAL;

                CREATE TABLE IF NOT EXISTS ResourceSamples (
                    Id                    INTEGER PRIMARY KEY AUTOINCREMENT,
                    JobId                 TEXT NOT NULL,
                    SampledAtUtc          TEXT NOT NULL,
                    CurrentModel          TEXT NULL,
                    LoadedModels          TEXT NULL,
                    GpuMemoryUsedMb       INTEGER NULL,
                    GpuMemoryTotalMb      INTEGER NULL,
                    GpuUtilizationPercent INTEGER NULL,
                    ModelVramMb           INTEGER NULL,
                    OllamaRamMb           INTEGER NULL
                );
                """;

            command.ExecuteNonQuery();
        }

        // C# null -> veritabanı NULL.
        private static object DbValue(object? value)
        {
            return value ?? DBNull.Value;
        }
    }
}
