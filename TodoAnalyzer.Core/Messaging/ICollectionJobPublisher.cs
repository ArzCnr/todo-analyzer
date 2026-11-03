
namespace TodoAnalyzer.Core.Messaging
{
    // Toplama işi mesajını kuyruğa gönderen bileşen.
    // Controller yalnızca bu arayüzü bilir; mesajın RabbitMQ'ya gittiğini bilmez.
    public interface ICollectionJobPublisher
    {
        // Mesajı kuyruğa gönderir. Dönüş, RabbitMQ mesajı aldığını onayladıktan sonra olur;
        // gönderilemezse istisna fırlatır.
        Task PublishAsync(
            CollectionJobMessage message,
            CancellationToken cancellationToken = default);
    }
}
