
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
            return DeclareDurableQueueAsync(channel, options.QueueName, cancellationToken);
        }

        public static Task DeclareEvaluationQueueAsync(
            IChannel channel,
            RabbitMqOptions options,
            CancellationToken cancellationToken = default)
        {
            return DeclareDurableQueueAsync(channel, options.EvaluationQueueName, cancellationToken);
        }

        // İki kuyruk da aynı ayarlarla tanımlanır.
        private static Task DeclareDurableQueueAsync(
            IChannel channel,
            string queueName,
            CancellationToken cancellationToken)
        {
            return channel.QueueDeclareAsync(
                queue: queueName,
                durable: true,      // RabbitMQ yeniden başlasa da kuyruk kalır.
                exclusive: false,   // Başka bağlantılar (Worker) da kullanabilir.
                autoDelete: false,  // Son consumer ayrılınca kuyruk silinmesin.
                arguments: null,
                cancellationToken: cancellationToken);
        }
    }
}
