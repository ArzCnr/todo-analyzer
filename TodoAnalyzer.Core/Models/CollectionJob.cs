
using System.Text.Json.Serialization;

namespace TodoAnalyzer.Core.Models
{
    // JSON dosyasında 0, 1, 2 yerine "Queued", "Running" gibi okunur yazılsın.
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum CollectionJobStatus
    {
        Queued,     // Kuyruğa alındı, işçinin almasını bekliyor.
        Running,    // İşçi şu an çalıştırıyor.
        Completed,  // Hatasız bitti.
        Failed      // Hata ile sonlandı veya yarıda kaldı.
    }

    public class CollectionJob
    {
        //Tek bir veri toplama isteğini temsil eder. İstemci bu kimlikle işin durumunu sorgular.
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        public CollectionJobStatus Status { get; set; } = CollectionJobStatus.Queued;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime? StartedAtUtc { get; set; }

        public DateTime? CompletedAtUtc { get; set; }

        // CollectAsync'in döndürdüğü özet mesaj (ör. "Uygun proje sayısı: 27/30").
        public string? ResultMessage { get; set; }

        // İş başarısız olursa hata mesajı.
        public string? Error { get; set; }
    }
}
