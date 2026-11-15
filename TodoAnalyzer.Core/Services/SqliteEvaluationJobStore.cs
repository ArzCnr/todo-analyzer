
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services
{
    // IEvaluationJobStore'un SQLite uygulaması.
    // Değerlendirme sonuçlarıyla aynı dosyada tutulur: ThesisData/llm_evaluations.db
    public class SqliteEvaluationJobStore : IEvaluationJobStore
    {
        private const string SelectColumns =
            """
            Id, Status, PromptVersion, Models, CreatedAtUtc, StartedAtUtc, CompletedAtUtc,
            Total, Processed, Skipped, Succeeded, Failed, CurrentModel, ResultMessage, Error
            """;

        private readonly string _connectionString;

        public SqliteEvaluationJobStore(IOptions<DatasetOptions> datasetOptions)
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

        public async Task CreateAsync(
            EvaluationJob job,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                """
                INSERT INTO EvaluationJobs (
                    Id, Status, PromptVersion, Models, CreatedAtUtc, StartedAtUtc, CompletedAtUtc,
                    Total, Processed, Skipped, Succeeded, Failed, CurrentModel, ResultMessage, Error)
                VALUES (
                    $id, $status, $promptVersion, $models, $createdAtUtc, $startedAtUtc, $completedAtUtc,
                    $total, $processed, $skipped, $succeeded, $failed, $currentModel, $resultMessage, $error);
                """;

            AddJobParameters(command, job);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        public async Task<EvaluationJob?> GetAsync(
            string id,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                $"SELECT {SelectColumns} FROM EvaluationJobs WHERE Id = $id;";

            command.Parameters.AddWithValue("$id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            return await reader.ReadAsync(cancellationToken)
                ? MapJob(reader)
                : null;
        }

        public async Task UpdateAsync(
            EvaluationJob job,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                """
                UPDATE EvaluationJobs SET
                    Status = $status,
                    PromptVersion = $promptVersion,
                    Models = $models,
                    CreatedAtUtc = $createdAtUtc,
                    StartedAtUtc = $startedAtUtc,
                    CompletedAtUtc = $completedAtUtc,
                    Total = $total,
                    Processed = $processed,
                    Skipped = $skipped,
                    Succeeded = $succeeded,
                    Failed = $failed,
                    CurrentModel = $currentModel,
                    ResultMessage = $resultMessage,
                    Error = $error
                WHERE Id = $id;
                """;

            AddJobParameters(command, job);

            int affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);

            if (affectedRows == 0)
            {
                throw new InvalidOperationException(
                    $"Güncellenecek değerlendirme işi bulunamadı: {job.Id}");
            }
        }

        public async Task<EvaluationJob?> GetActiveJobAsync(
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                $"""
                SELECT {SelectColumns} FROM EvaluationJobs
                WHERE Status IN ($queued, $running)
                ORDER BY CreatedAtUtc DESC
                LIMIT 1;
                """;

            command.Parameters.AddWithValue("$queued", CollectionJobStatus.Queued.ToString());
            command.Parameters.AddWithValue("$running", CollectionJobStatus.Running.ToString());

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            return await reader.ReadAsync(cancellationToken)
                ? MapJob(reader)
                : null;
        }

        public async Task<List<EvaluationJob>> ListRecentAsync(
            int count,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                $"""
                SELECT {SelectColumns} FROM EvaluationJobs
                ORDER BY CreatedAtUtc DESC
                LIMIT $count;
                """;

            command.Parameters.AddWithValue("$count", count);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var jobs = new List<EvaluationJob>();

            while (await reader.ReadAsync(cancellationToken))
            {
                jobs.Add(MapJob(reader));
            }

            return jobs;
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

                CREATE TABLE IF NOT EXISTS EvaluationJobs (
                    Id             TEXT PRIMARY KEY,
                    Status         TEXT NOT NULL,
                    PromptVersion  TEXT NOT NULL,
                    Models         TEXT NOT NULL,
                    CreatedAtUtc   TEXT NOT NULL,
                    StartedAtUtc   TEXT NULL,
                    CompletedAtUtc TEXT NULL,
                    Total          INTEGER NOT NULL DEFAULT 0,
                    Processed      INTEGER NOT NULL DEFAULT 0,
                    Skipped        INTEGER NOT NULL DEFAULT 0,
                    Succeeded      INTEGER NOT NULL DEFAULT 0,
                    Failed         INTEGER NOT NULL DEFAULT 0,
                    CurrentModel   TEXT NULL,
                    ResultMessage  TEXT NULL,
                    Error          TEXT NULL
                );
                """;

            command.ExecuteNonQuery();
        }

        private async Task<SqliteConnection> OpenAsync(
            CancellationToken cancellationToken)
        {
            var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            return connection;
        }

        private static void AddJobParameters(
            SqliteCommand command,
            EvaluationJob job)
        {
            command.Parameters.AddWithValue("$id", job.Id);
            command.Parameters.AddWithValue("$status", job.Status.ToString());
            command.Parameters.AddWithValue("$promptVersion", job.PromptVersion);
            command.Parameters.AddWithValue("$models", job.Models);
            command.Parameters.AddWithValue("$createdAtUtc", ToDbValue(job.CreatedAtUtc));
            command.Parameters.AddWithValue("$startedAtUtc", ToDbValue(job.StartedAtUtc));
            command.Parameters.AddWithValue("$completedAtUtc", ToDbValue(job.CompletedAtUtc));
            command.Parameters.AddWithValue("$total", job.Total);
            command.Parameters.AddWithValue("$processed", job.Processed);
            command.Parameters.AddWithValue("$skipped", job.Skipped);
            command.Parameters.AddWithValue("$succeeded", job.Succeeded);
            command.Parameters.AddWithValue("$failed", job.Failed);
            command.Parameters.AddWithValue("$currentModel", (object?)job.CurrentModel ?? DBNull.Value);
            command.Parameters.AddWithValue("$resultMessage", (object?)job.ResultMessage ?? DBNull.Value);
            command.Parameters.AddWithValue("$error", (object?)job.Error ?? DBNull.Value);
        }

        private static EvaluationJob MapJob(SqliteDataReader reader)
        {
            string? GetNullableString(string column)
            {
                int ordinal = reader.GetOrdinal(column);
                return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
            }

            DateTime? GetNullableDate(string column)
            {
                var value = GetNullableString(column);
                return value == null ? null : ParseDate(value);
            }

            return new EvaluationJob
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Status = Enum.Parse<CollectionJobStatus>(reader.GetString(reader.GetOrdinal("Status"))),
                PromptVersion = reader.GetString(reader.GetOrdinal("PromptVersion")),
                Models = reader.GetString(reader.GetOrdinal("Models")),
                CreatedAtUtc = ParseDate(reader.GetString(reader.GetOrdinal("CreatedAtUtc"))),
                StartedAtUtc = GetNullableDate("StartedAtUtc"),
                CompletedAtUtc = GetNullableDate("CompletedAtUtc"),
                Total = reader.GetInt32(reader.GetOrdinal("Total")),
                Processed = reader.GetInt32(reader.GetOrdinal("Processed")),
                Skipped = reader.GetInt32(reader.GetOrdinal("Skipped")),
                Succeeded = reader.GetInt32(reader.GetOrdinal("Succeeded")),
                Failed = reader.GetInt32(reader.GetOrdinal("Failed")),
                CurrentModel = GetNullableString("CurrentModel"),
                ResultMessage = GetNullableString("ResultMessage"),
                Error = GetNullableString("Error")
            };
        }

        // Tarihler ISO 8601 metni olarak saklanır; metin olarak da doğru sıralanır.
        private static object ToDbValue(DateTime? value)
        {
            return value.HasValue
                ? value.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
                : DBNull.Value;
        }

        private static DateTime ParseDate(string value)
        {
            return DateTime.Parse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind);
        }
    }
}
