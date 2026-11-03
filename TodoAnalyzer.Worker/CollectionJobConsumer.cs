using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TodoAnalyzer.Core.Messaging;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Worker;

// RabbitMQ'daki collection-jobs kuyruğunu dinler ve her mesaj için toplama işini çalıştırır.
// prefetch = 1 olduğu için aynı anda yalnızca bir iş işlenir.
public class CollectionJobConsumer : BackgroundService
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan InFlightShutdownWait = TimeSpan.FromSeconds(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICollectionJobStore _jobStore;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<CollectionJobConsumer> _logger;

    // O an işlenen mesajın görevi; kapanırken bitmesini kısa süre bekleriz.
    private Task _inFlight = Task.CompletedTask;

    public CollectionJobConsumer(
        IServiceScopeFactory scopeFactory,
        ICollectionJobStore jobStore,
        IOptions<RabbitMqOptions> options,
        ILogger<CollectionJobConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _jobStore = jobStore;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // RabbitMQ kapalıysa veya bağlantı koparsa bekleyip yeniden bağlan.
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "RabbitMQ bağlantısı kurulamadı veya koptu: {Message}. " +
                    "{Delay} sn sonra tekrar denenecek.",
                    ex.Message,
                    ReconnectDelay.TotalSeconds);
            }

            try
            {
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    // Bağlanır, kuyruğa abone olur ve bağlantı kapanana veya uygulama durdurulana kadar bekler.
    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _options.HostName,
            Port = _options.Port,
            UserName = _options.UserName,
            Password = _options.Password,
            ClientProvidedName = "TodoAnalyzer.Worker (consumer)",
            // Yeniden bağlanmayı ExecuteAsync döngüsü yapıyor; kütüphanenin
            // otomatik kurtarması da açık olursa iki ayrı abonelik oluşabilir.
            AutomaticRecoveryEnabled = false
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(
            cancellationToken: stoppingToken);

        // Bağlantı herhangi bir nedenle kapanınca beklemeyi bitir.
        var connectionClosed = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.ConnectionShutdownAsync += (_, args) =>
        {
            connectionClosed.TrySetResult();
            return Task.CompletedTask;
        };

        await RabbitMqTopology.DeclareCollectionQueueAsync(
            channel,
            _options,
            stoppingToken);

        // Ack edilmemiş en fazla 1 mesaj: aynı anda iki toplama işi çalışmaz.
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += (_, delivery) =>
        {
            _inFlight = HandleMessageAsync(channel, delivery, stoppingToken);
            return _inFlight;
        };

        // autoAck: false -> mesaj biz ack edene kadar kuyrukta "Unacked" olarak kalır.
        await channel.BasicConsumeAsync(
            queue: _options.QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "'{Queue}' kuyruğu dinleniyor. Mesaj bekleniyor...",
            _options.QueueName);

        try
        {
            await connectionClosed.Task.WaitAsync(stoppingToken);
        }
        finally
        {
            // Uygulama durdurulurken işlenen mesaja Queued + Nack yapma fırsatı ver.
            await Task.WhenAny(_inFlight, Task.Delay(InFlightShutdownWait));
        }

        if (!stoppingToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("RabbitMQ bağlantısı kapandı.");
        }
    }

    private async Task HandleMessageAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken)
    {
        CollectionJobMessage? message = null;

        try
        {
            message = JsonSerializer.Deserialize<CollectionJobMessage>(delivery.Body.Span);
        }
        catch (JsonException)
        {
            // Okunamayan mesaj tekrar denense de okunamaz; kuyruğa geri koyma.
        }

        if (string.IsNullOrWhiteSpace(message?.JobId))
        {
            _logger.LogError("Geçersiz mesaj atlandı (DeliveryTag: {Tag}).", delivery.DeliveryTag);

            await channel.BasicRejectAsync(
                delivery.DeliveryTag,
                requeue: false,
                CancellationToken.None);

            return;
        }

        var job = await _jobStore.GetAsync(message.JobId, CancellationToken.None);

        if (job == null)
        {
            _logger.LogWarning("İş kaydı bulunamadı, mesaj atlandı: {JobId}", message.JobId);
            await AckAsync(channel, delivery.DeliveryTag);
            return;
        }

        // Aynı mesaj ikinci kez gelmiş olabilir (ör. ack gönderilemeden bağlantı koptu).
        if (job.Status is CollectionJobStatus.Completed or CollectionJobStatus.Failed)
        {
            _logger.LogInformation(
                "İş zaten sonuçlanmış ({Status}), mesaj atlandı: {JobId}",
                job.Status,
                job.Id);

            await AckAsync(channel, delivery.DeliveryTag);
            return;
        }

        // Running durumunda gelen mesaj: önceki Worker iş ortasında kapanmış.
        // CollectAsync kabul edilmiş projeleri atladığı için kaldığı yerden devam eder.
        if (delivery.Redelivered || job.Status == CollectionJobStatus.Running)
        {
            _logger.LogInformation("İş yeniden teslim edildi, devam ediliyor: {JobId}", job.Id);
        }

        job.Status = CollectionJobStatus.Running;
        job.StartedAtUtc ??= DateTime.UtcNow;
        job.Error = null;
        await _jobStore.UpdateAsync(job, CancellationToken.None);

        _logger.LogInformation("TOPLAMA BAŞLADI: {JobId}", job.Id);

        var stopwatch = Stopwatch.StartNew();

        try
        {
            // GitHubCollectionService Scoped kayıtlı; HTTP isteği olmadığı için scope'u biz açıyoruz.
            using var scope = _scopeFactory.CreateScope();

            var collectionService = scope.ServiceProvider
                .GetRequiredService<GitHubCollectionService>();

            string result = await collectionService.CollectAsync(stoppingToken);

            job.Status = CollectionJobStatus.Completed;
            job.CompletedAtUtc = DateTime.UtcNow;
            job.ResultMessage = $"{result} (Süre: {stopwatch.Elapsed:hh\\:mm\\:ss})";
            await _jobStore.UpdateAsync(job, CancellationToken.None);

            _logger.LogInformation("TOPLAMA TAMAMLANDI: {JobId} - {Result}", job.Id, job.ResultMessage);

            await AckAsync(channel, delivery.DeliveryTag);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Worker kapatılıyor: iş bitmedi, sonraki açılışta kaldığı yerden devam etsin.
            job.Status = CollectionJobStatus.Queued;
            await _jobStore.UpdateAsync(job, CancellationToken.None);

            _logger.LogWarning("Worker durduruluyor, iş kuyruğa geri bırakıldı: {JobId}", job.Id);

            try
            {
                await channel.BasicNackAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    requeue: true,
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                // Bağlantı kapanırken RabbitMQ ack edilmemiş mesajı zaten geri koyar.
                _logger.LogDebug("Nack gönderilemedi: {Message}", ex.Message);
            }
        }
        catch (Exception ex)
        {
            // Hata kalıcı olabilir; tekrar denemek sonsuz döngüye yol açar. Failed + Ack.
            job.Status = CollectionJobStatus.Failed;
            job.CompletedAtUtc = DateTime.UtcNow;
            job.Error = ex.Message;
            await _jobStore.UpdateAsync(job, CancellationToken.None);

            _logger.LogError(ex, "TOPLAMA BAŞARISIZ: {JobId}", job.Id);

            await AckAsync(channel, delivery.DeliveryTag);
        }
    }

    private async Task AckAsync(IChannel channel, ulong deliveryTag)
    {
        try
        {
            await channel.BasicAckAsync(
                deliveryTag,
                multiple: false,
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Ack gönderilemezse mesaj yeniden teslim edilir; iş kaydı sonuçlanmış
            // olduğu için ikinci teslimat yukarıdaki kontrolle atlanır.
            _logger.LogWarning("Ack gönderilemedi: {Message}", ex.Message);
        }
    }
}
