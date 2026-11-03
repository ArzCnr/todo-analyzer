
using RabbitMQ.Client;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Messaging
{
    // Kuyruk tanımı tek yerde tutulur; Api (publisher) ve Worker (consumer) aynı metodu çağırır.
    // Aynı kuyruk farklı ayarlarla tanımlanırsa RabbitMQ PRECONDITION_FAILED hatası verir.
    public static class RabbitMqTopology
    {
        // Kuyruk yoksa oluşturur, varsa dokunmaz.
        public static Task DeclareCollectionQueueAsync(
            IChannel channel,
            RabbitMqOptions options,
            CancellationToken cancellationToken = default)
        {
            return channel.QueueDeclareAsync(
                queue: options.QueueName,
                durable: true,      // RabbitMQ yeniden başlasa da kuyruk kalır.
                exclusive: false,   // Başka bağlantılar (Worker) da kullanabilir.
                autoDelete: false,  // Son consumer ayrılınca kuyruk silinmesin.
                arguments: null,
                cancellationToken: cancellationToken);
        }
    }
}
