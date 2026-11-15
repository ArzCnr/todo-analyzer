
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Messaging
{
    // ICollectionJobPublisher ve IEvaluationJobPublisher'ın RabbitMQ uygulaması.
    // Singleton olarak kaydedilir: iki kuyruk için de tek connection ve tek channel kullanılır.
    public sealed class RabbitMqJobPublisher
        : ICollectionJobPublisher, IEvaluationJobPublisher, IAsyncDisposable
    {
        private readonly RabbitMqOptions _options;

        // Channel aynı anda birden fazla thread tarafından kullanılmamalı;
        // eşzamanlı istekler bu kilitle sıraya girer.
        private readonly SemaphoreSlim _lock = new(1, 1);

        private IConnection? _connection;
        private IChannel? _channel;

        public RabbitMqJobPublisher(IOptions<RabbitMqOptions> options)
        {
            _options = options.Value;
        }

        public Task PublishAsync(
            CollectionJobMessage message,
            CancellationToken cancellationToken = default)
        {
            return PublishToQueueAsync(
                _options.QueueName,
                message.JobId,
                message,
                cancellationToken);
        }

        public Task PublishAsync(
            EvaluationJobMessage message,
            CancellationToken cancellationToken = default)
        {
            return PublishToQueueAsync(
                _options.EvaluationQueueName,
                message.JobId,
                message,
                cancellationToken);
        }

        private async Task PublishToQueueAsync<TMessage>(
            string queueName,
            string messageId,
            TMessage message,
            CancellationToken cancellationToken)
        {
            await _lock.WaitAsync(cancellationToken);

            try
            {
                var channel = await GetChannelAsync(cancellationToken);

                // {"JobId":"3f2a..."} -> byte[]; RabbitMQ mesaj gövdesini bayt dizisi olarak taşır.
                var body = JsonSerializer.SerializeToUtf8Bytes(message);

                var properties = new BasicProperties
                {
                    // Mesaj diske yazılır; RabbitMQ yeniden başlasa da kaybolmaz.
                    Persistent = true,
                    ContentType = "application/json",
                    MessageId = messageId
                };

                // Publisher confirms açık olduğu için bu çağrı, RabbitMQ mesajı
                // aldığını onaylayana kadar bekler; onaylanmazsa istisna fırlatır.
                await channel.BasicPublishAsync(
                    exchange: "",              // Default exchange.
                    routingKey: queueName,     // Aynı adı taşıyan kuyruğa iletilir.
                    mandatory: true,           // Kuyruk yoksa mesaj sessizce kaybolmasın.
                    basicProperties: properties,
                    body: body,
                    cancellationToken: cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }

        // Bağlantı ve kanalı ilk kullanımda açar; kopmuşsa yeniden açar.
        // Kilit içinden çağrılır.
        private async Task<IChannel> GetChannelAsync(
            CancellationToken cancellationToken)
        {
            if (_channel is { IsOpen: true })
            {
                return _channel;
            }

            await CloseAsync();

            var factory = new ConnectionFactory
            {
                HostName = _options.HostName,
                Port = _options.Port,
                UserName = _options.UserName,
                Password = _options.Password,
                // Management UI'daki Connections sekmesinde bu adla görünür.
                ClientProvidedName = "TodoAnalyzer.Api (publisher)"
            };

            _connection = await factory.CreateConnectionAsync(cancellationToken);

            _channel = await _connection.CreateChannelAsync(
                new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true),
                cancellationToken);

            await RabbitMqTopology.DeclareCollectionQueueAsync(
                _channel,
                _options,
                cancellationToken);

            await RabbitMqTopology.DeclareEvaluationQueueAsync(
                _channel,
                _options,
                cancellationToken);

            return _channel;
        }

        private async Task CloseAsync()
        {
            if (_channel != null)
            {
                await _channel.DisposeAsync();
                _channel = null;
            }

            if (_connection != null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }
        }

        // Uygulama kapanırken DI container tarafından çağrılır.
        public async ValueTask DisposeAsync()
        {
            await CloseAsync();
            _lock.Dispose();
        }
    }
}
