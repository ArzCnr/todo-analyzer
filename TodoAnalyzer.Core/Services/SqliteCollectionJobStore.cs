
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services
{
    // ICollectionJobStore'un SQLite uygulaması.
    // Veritabanı dosyası ThesisData klasöründedir; Api ve Worker aynı dosyayı kullanır.
    public class SqliteCollectionJobStore : ICollectionJobStore
    {
        private const string SelectColumns =
            "Id, Status, CreatedAtUtc, StartedAtUtc, CompletedAtUtc, ResultMessage, Error";

        private readonly string _connectionString;

        public SqliteCollectionJobStore(IOptions<DatasetOptions> datasetOptions)
        {
            var databasePath = Path.Combine(
                datasetOptions.Value.RootPath,
                "collection_jobs.db");

            Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);

            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                // Dosya yoksa oluştur.
                Mode = SqliteOpenMode.ReadWriteCreate,
                // Diğer süreç yazarken kilit açılana kadar en fazla 30 sn bekle.
                DefaultTimeout = 30
            }.ToString();

            EnsureCreated();
        }

        public async Task CreateAsync(
            CollectionJob job,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                """
                INSERT INTO CollectionJobs
                    (Id, Status, CreatedAtUtc, StartedAtUtc, CompletedAtUtc, ResultMessage, Error)
                VALUES
                    ($id, $status, $createdAtUtc, $startedAtUtc, $completedAtUtc, $resultMessage, $error);
                """;

            AddJobParameters(command, job);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        public async Task<CollectionJob?> GetAsync(
            string id,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                $"SELECT {SelectColumns} FROM CollectionJobs WHERE Id = $id;";

            // Değer SQL metnine eklenmez, parametre olarak gönderilir (SQL injection'a karşı).
            command.Parameters.AddWithValue("$id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            return await reader.ReadAsync(cancellationToken)
                ? MapJob(reader)
                : null;
        }

        public async Task UpdateAsync(
            CollectionJob job,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                """
                UPDATE CollectionJobs SET
                    Status = $status,
                    CreatedAtUtc = $createdAtUtc,
                    StartedAtUtc = $startedAtUtc,
                    CompletedAtUtc = $completedAtUtc,
                    ResultMessage = $resultMessage,
                    Error = $error
                WHERE Id = $id;
                """;

            AddJobParameters(command, job);

            int affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);

            if (affectedRows == 0)
            {
                throw new InvalidOperationException(
                    $"Güncellenecek iş bulunamadı: {job.Id}");
            }
        }

        public async Task<CollectionJob?> GetActiveJobAsync(
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                $"""
                SELECT {SelectColumns} FROM CollectionJobs
                WHERE Status IN ($queued, $running)
                ORDER BY CreatedAtUtc DESC
                LIMIT 1;
                """;

            command.Parameters.AddWithValue(
                "$queued", CollectionJobStatus.Queued.ToString());
            command.Parameters.AddWithValue(
                "$running", CollectionJobStatus.Running.ToString());

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            return await reader.ReadAsync(cancellationToken)
                ? MapJob(reader)
                : null;
        }

        public async Task<List<CollectionJob>> ListRecentAsync(
            int count,
            CancellationToken cancellationToken = default)
        {
            await using var connection = await OpenAsync(cancellationToken);

            var command = connection.CreateCommand();
            command.CommandText =
                $"""
                SELECT {SelectColumns} FROM CollectionJobs
                ORDER BY CreatedAtUtc DESC
                LIMIT $count;
                """;

            command.Parameters.AddWithValue("$count", count);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var jobs = new List<CollectionJob>();

            while (await reader.ReadAsync(cancellationToken))
            {
                jobs.Add(MapJob(reader));
            }

            return jobs;
        }

        // Tablo yoksa oluşturur. Uygulama başına bir kez, depo ilk oluşturulduğunda çalışır.
        private void EnsureCreated()
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            var command = connection.CreateCommand();
            command.CommandText =
                """
                PRAGMA journal_mode = WAL;

                CREATE TABLE IF NOT EXISTS CollectionJobs (
                    Id             TEXT PRIMARY KEY,
                    Status         TEXT NOT NULL,
                    CreatedAtUtc   TEXT NOT NULL,
                    StartedAtUtc   TEXT NULL,
                    CompletedAtUtc TEXT NULL,
                    ResultMessage  TEXT NULL,
                    Error          TEXT NULL
                );
                """;

            command.ExecuteNonQuery();
        }

        private async Task<SqliteConnection> OpenAsync(
            CancellationToken cancellationToken)
        {
            // Her işlem kendi kısa ömürlü bağlantısını açar.
            var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            return connection;
        }

        private static void AddJobParameters(
            SqliteCommand command,
            CollectionJob job)
        {
            command.Parameters.AddWithValue("$id", job.Id);
            command.Parameters.AddWithValue("$status", job.Status.ToString());
            command.Parameters.AddWithValue("$createdAtUtc", ToDbValue(job.CreatedAtUtc));
            command.Parameters.AddWithValue("$startedAtUtc", ToDbValue(job.StartedAtUtc));
            command.Parameters.AddWithValue("$completedAtUtc", ToDbValue(job.CompletedAtUtc));
            command.Parameters.AddWithValue("$resultMessage", (object?)job.ResultMessage ?? DBNull.Value);
            command.Parameters.AddWithValue("$error", (object?)job.Error ?? DBNull.Value);
        }

        // Okunan satırı CollectionJob nesnesine çevirir.
        // Sütun sırası SelectColumns ile aynıdır.
        private static CollectionJob MapJob(SqliteDataReader reader)
        {
            return new CollectionJob
            {
                Id = reader.GetString(0),
                Status = Enum.Parse<CollectionJobStatus>(reader.GetString(1)),
                CreatedAtUtc = ParseDate(reader.GetString(2)),
                StartedAtUtc = reader.IsDBNull(3) ? null : ParseDate(reader.GetString(3)),
                CompletedAtUtc = reader.IsDBNull(4) ? null : ParseDate(reader.GetString(4)),
                ResultMessage = reader.IsDBNull(5) ? null : reader.GetString(5),
                Error = reader.IsDBNull(6) ? null : reader.GetString(6)
            };
        }

        // SQLite'ta ayrı bir tarih tipi yoktur; tarihler ISO 8601 metni olarak saklanır.
        // "O" biçimi (2026-10-27T14:05:09.1234567Z) hem okunur hem de metin olarak doğru sıralanır.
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
