
using TodoAnalyzer.Core.Models;

namespace TodoAnalyzer.Core.Services
{
    // Toplama işlerinin (CollectionJob) kalıcı olarak saklandığı depo.
    // Api ve Worker yalnızca bu arayüzü bilir; verinin nerede tutulduğu
    // (SQLite, başka bir veritabanı vb.) uygulama sınıfının işidir.
    public interface ICollectionJobStore
    {
        // Yeni bir iş kaydı ekler. Api, mesajı kuyruğa göndermeden önce çağırır.
        Task CreateAsync(
            CollectionJob job,
            CancellationToken cancellationToken = default);

        // Kimliğe göre işi getirir; bulunamazsa null döner.
        Task<CollectionJob?> GetAsync(
            string id,
            CancellationToken cancellationToken = default);

        // Mevcut işin durumunu ve sonuç alanlarını günceller.
        // Worker; Running, Completed ve Failed geçişlerinde çağırır.
        Task UpdateAsync(
            CollectionJob job,
            CancellationToken cancellationToken = default);

        // Queued veya Running durumundaki işi getirir; yoksa null döner.
        // Aynı anda ikinci bir toplama işi başlatılmasını engellemek için kullanılır.
        Task<CollectionJob?> GetActiveJobAsync(
            CancellationToken cancellationToken = default);

        // En yeni işleri oluşturulma zamanına göre azalan sırada getirir.
        Task<List<CollectionJob>> ListRecentAsync(
            int count,
            CancellationToken cancellationToken = default);
    }
}
