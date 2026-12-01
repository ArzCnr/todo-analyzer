
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services
{
    // ILlmEvaluationStore'un SQLite uygulaması.
    // Sonuçlar iş kayıtlarından ayrı bir dosyada tutulur: ThesisData/llm_evaluations.db
    public class SqliteLlmEvaluationStore : ILlmEvaluationStore
    {
        private const string SelectColumns =
            """
            Id, RunId, ProjectFolder, ProjectName, ItemId, ItemType, FilePath, Line, CommentText, CodeContext,
            Model, ModelDigest, PromptVersion, Success, Error, Category, Priority, Rationale, RawResponse, RequestJson,
            TotalDurationMs, LoadDurationMs, PromptEvalDurationMs, EvalDurationMs,
            PromptTokens, OutputTokens, WallDurationMs, CreatedAtUtc
            """;

        private readonly string _connectionString;

        public SqliteLlmEvaluationStore(IOptions<DatasetOptions> datasetOptions)
        {
            var databasePath = Path.Combine(
                datasetOptions.Value.RootPath,
                "llm_evaluations.db");

            Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);

            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                // Başka bir süreç (ör. DB Browser) yazarken en fazla 30 sn bekle.
                DefaultTimeout = 30
            }.ToString();

            EnsureCreated();
        }

        public async Task<HashSet<string>> GetCompletedKeysAsync(
            string model,
            string promptVersion,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                """
                SELECT ProjectFolder, ItemId FROM LlmEvaluations
                WHERE Model = $model AND PromptVersion = $promptVersion AND Success = 1;
                """;

            command.Parameters.AddWithValue("$model", model);
            command.Parameters.AddWithValue("$promptVersion", promptVersion);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            while (await reader.ReadAsync(cancellationToken))
            {
                keys.Add(LlmEvaluation.CreateKey(reader.GetString(0), reader.GetInt32(1)));
            }

            return keys;
        }

        public async Task SaveAsync(
            LlmEvaluation evaluation,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();

            // Upsert: satır yoksa ekle, aynı anahtarla varsa güncelle.
            // "excluded", eklenmeye çalışılan yeni değerleri ifade eder.
            command.CommandText =
                """
                INSERT INTO LlmEvaluations (
                    RunId, ProjectFolder, ProjectName, ItemId, ItemType, FilePath, Line, CommentText, CodeContext,
                    Model, ModelDigest, PromptVersion, Success, Error, Category, Priority, Rationale, RawResponse, RequestJson,
                    TotalDurationMs, LoadDurationMs, PromptEvalDurationMs, EvalDurationMs,
                    PromptTokens, OutputTokens, WallDurationMs, CreatedAtUtc)
                VALUES (
                    $runId, $projectFolder, $projectName, $itemId, $itemType, $filePath, $line, $commentText, $codeContext,
                    $model, $modelDigest, $promptVersion, $success, $error, $category, $priority, $rationale, $rawResponse, $requestJson,
                    $totalDurationMs, $loadDurationMs, $promptEvalDurationMs, $evalDurationMs,
                    $promptTokens, $outputTokens, $wallDurationMs, $createdAtUtc)
                ON CONFLICT (ProjectFolder, ItemId, Model, PromptVersion) DO UPDATE SET
                    RunId = excluded.RunId,
                    ProjectName = excluded.ProjectName,
                    ItemType = excluded.ItemType,
                    FilePath = excluded.FilePath,
                    Line = excluded.Line,
                    CommentText = excluded.CommentText,
                    CodeContext = excluded.CodeContext,
                    ModelDigest = excluded.ModelDigest,
                    Success = excluded.Success,
                    Error = excluded.Error,
                    Category = excluded.Category,
                    Priority = excluded.Priority,
                    Rationale = excluded.Rationale,
                    RawResponse = excluded.RawResponse,
                    RequestJson = excluded.RequestJson,
                    TotalDurationMs = excluded.TotalDurationMs,
                    LoadDurationMs = excluded.LoadDurationMs,
                    PromptEvalDurationMs = excluded.PromptEvalDurationMs,
                    EvalDurationMs = excluded.EvalDurationMs,
                    PromptTokens = excluded.PromptTokens,
                    OutputTokens = excluded.OutputTokens,
                    WallDurationMs = excluded.WallDurationMs,
                    CreatedAtUtc = excluded.CreatedAtUtc;
                """;

            command.Parameters.AddWithValue("$runId", DbValue(evaluation.RunId));
            command.Parameters.AddWithValue("$projectFolder", evaluation.ProjectFolder);
            command.Parameters.AddWithValue("$projectName", evaluation.ProjectName);
            command.Parameters.AddWithValue("$itemId", evaluation.ItemId);
            command.Parameters.AddWithValue("$itemType", evaluation.ItemType);
            command.Parameters.AddWithValue("$filePath", evaluation.FilePath);
            command.Parameters.AddWithValue("$line", evaluation.Line);
            command.Parameters.AddWithValue("$commentText", evaluation.CommentText);
            command.Parameters.AddWithValue("$codeContext", evaluation.CodeContext);
            command.Parameters.AddWithValue("$model", evaluation.Model);
            command.Parameters.AddWithValue("$modelDigest", DbValue(evaluation.ModelDigest));
            command.Parameters.AddWithValue("$promptVersion", evaluation.PromptVersion);
            command.Parameters.AddWithValue("$success", evaluation.Success ? 1 : 0);
            command.Parameters.AddWithValue("$error", DbValue(evaluation.Error));
            command.Parameters.AddWithValue("$category", DbValue(evaluation.Category));
            command.Parameters.AddWithValue("$priority", DbValue(evaluation.Priority));
            command.Parameters.AddWithValue("$rationale", DbValue(evaluation.Rationale));
            command.Parameters.AddWithValue("$rawResponse", DbValue(evaluation.RawResponse));
            command.Parameters.AddWithValue("$requestJson", DbValue(evaluation.RequestJson));
            command.Parameters.AddWithValue("$totalDurationMs", DbValue(evaluation.TotalDurationMs));
            command.Parameters.AddWithValue("$loadDurationMs", DbValue(evaluation.LoadDurationMs));
            command.Parameters.AddWithValue("$promptEvalDurationMs", DbValue(evaluation.PromptEvalDurationMs));
            command.Parameters.AddWithValue("$evalDurationMs", DbValue(evaluation.EvalDurationMs));
            command.Parameters.AddWithValue("$promptTokens", DbValue(evaluation.PromptTokens));
            command.Parameters.AddWithValue("$outputTokens", DbValue(evaluation.OutputTokens));
            command.Parameters.AddWithValue("$wallDurationMs", evaluation.WallDurationMs);
            command.Parameters.AddWithValue(
                "$createdAtUtc",
                evaluation.CreatedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        public async Task<List<LlmEvaluation>> ListAsync(
            string promptVersion,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                $"""
                SELECT {SelectColumns} FROM LlmEvaluations
                WHERE PromptVersion = $promptVersion
                ORDER BY ProjectFolder, ItemId, Model;
                """;

            command.Parameters.AddWithValue("$promptVersion", promptVersion);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var evaluations = new List<LlmEvaluation>();

            while (await reader.ReadAsync(cancellationToken))
            {
                evaluations.Add(MapEvaluation(reader));
            }

            return evaluations;
        }

        // Tablo yoksa oluşturur. Depo ilk oluşturulduğunda (uygulama başına bir kez) çalışır.
        private void EnsureCreated()
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText =
                """
                PRAGMA journal_mode = WAL;

                CREATE TABLE IF NOT EXISTS LlmEvaluations (
                    Id                   INTEGER PRIMARY KEY AUTOINCREMENT,
                    RunId                TEXT NULL,
                    ProjectFolder        TEXT NOT NULL,
                    ProjectName          TEXT NOT NULL,
                    ItemId               INTEGER NOT NULL,
                    ItemType             TEXT NOT NULL,
                    FilePath             TEXT NOT NULL,
                    Line                 INTEGER NOT NULL,
                    CommentText          TEXT NOT NULL,
                    CodeContext          TEXT NOT NULL,
                    Model                TEXT NOT NULL,
                    ModelDigest          TEXT NULL,
                    PromptVersion        TEXT NOT NULL,
                    Success              INTEGER NOT NULL,
                    Error                TEXT NULL,
                    Category             TEXT NULL,
                    Priority             TEXT NULL,
                    Rationale            TEXT NULL,
                    RawResponse          TEXT NULL,
                    RequestJson          TEXT NULL,
                    TotalDurationMs      REAL NULL,
                    LoadDurationMs       REAL NULL,
                    PromptEvalDurationMs REAL NULL,
                    EvalDurationMs       REAL NULL,
                    PromptTokens         INTEGER NULL,
                    OutputTokens         INTEGER NULL,
                    WallDurationMs       REAL NOT NULL,
                    CreatedAtUtc         TEXT NOT NULL,
                    UNIQUE (ProjectFolder, ItemId, Model, PromptVersion)
                );
                """;

            command.ExecuteNonQuery();

            // Tablo bu sütun eklenmeden önce oluşturulduysa sütunu sonradan ekle.
            // Mevcut satırlar silinmez; eski satırlarda RequestJson boş (NULL) kalır.
            AddColumnIfMissing(connection, "RequestJson", "TEXT NULL");
        }

        private static void AddColumnIfMissing(
            SqliteConnection connection,
            string columnName,
            string columnDefinition)
        {
            var check = connection.CreateCommand();
            check.CommandText =
                "SELECT COUNT(*) FROM pragma_table_info('LlmEvaluations') WHERE name = $name;";
            check.Parameters.AddWithValue("$name", columnName);

            long count = (long)check.ExecuteScalar()!;

            if (count == 0)
            {
                var alter = connection.CreateCommand();
                alter.CommandText =
                    $"ALTER TABLE LlmEvaluations ADD COLUMN {columnName} {columnDefinition};";
                alter.ExecuteNonQuery();
            }
        }

        private async Task<SqliteConnection> OpenAsync(
            CancellationToken cancellationToken)
        {
            // Her işlem kendi kısa ömürlü bağlantısını açar.
            var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            return connection;
        }

        // C# null -> veritabanı NULL.
        private static object DbValue(object? value)
        {
            return value ?? DBNull.Value;
        }

        // Sütunlar adla okunur; SelectColumns sırası değişse de eşleme bozulmaz.
        private static LlmEvaluation MapEvaluation(SqliteDataReader reader)
        {
            string? GetNullableString(string column)
            {
                int ordinal = reader.GetOrdinal(column);
                return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
            }

            double? GetNullableDouble(string column)
            {
                int ordinal = reader.GetOrdinal(column);
                return reader.IsDBNull(ordinal) ? null : reader.GetDouble(ordinal);
            }

            int? GetNullableInt(string column)
            {
                int ordinal = reader.GetOrdinal(column);
                return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
            }

            return new LlmEvaluation
            {
                Id = reader.GetInt64(reader.GetOrdinal("Id")),
                RunId = GetNullableString("RunId"),
                ProjectFolder = reader.GetString(reader.GetOrdinal("ProjectFolder")),
                ProjectName = reader.GetString(reader.GetOrdinal("ProjectName")),
                ItemId = reader.GetInt32(reader.GetOrdinal("ItemId")),
                ItemType = reader.GetString(reader.GetOrdinal("ItemType")),
                FilePath = reader.GetString(reader.GetOrdinal("FilePath")),
                Line = reader.GetInt32(reader.GetOrdinal("Line")),
                CommentText = reader.GetString(reader.GetOrdinal("CommentText")),
                CodeContext = reader.GetString(reader.GetOrdinal("CodeContext")),
                Model = reader.GetString(reader.GetOrdinal("Model")),
                ModelDigest = GetNullableString("ModelDigest"),
                PromptVersion = reader.GetString(reader.GetOrdinal("PromptVersion")),
                Success = reader.GetInt32(reader.GetOrdinal("Success")) == 1,
                Error = GetNullableString("Error"),
                Category = GetNullableString("Category"),
                Priority = GetNullableString("Priority"),
                Rationale = GetNullableString("Rationale"),
                RawResponse = GetNullableString("RawResponse"),
                RequestJson = GetNullableString("RequestJson"),
                TotalDurationMs = GetNullableDouble("TotalDurationMs"),
                LoadDurationMs = GetNullableDouble("LoadDurationMs"),
                PromptEvalDurationMs = GetNullableDouble("PromptEvalDurationMs"),
                EvalDurationMs = GetNullableDouble("EvalDurationMs"),
                PromptTokens = GetNullableInt("PromptTokens"),
                OutputTokens = GetNullableInt("OutputTokens"),
                WallDurationMs = reader.GetDouble(reader.GetOrdinal("WallDurationMs")),
                CreatedAtUtc = DateTime.Parse(
                    reader.GetString(reader.GetOrdinal("CreatedAtUtc")),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind)
            };
        }
    }
}
