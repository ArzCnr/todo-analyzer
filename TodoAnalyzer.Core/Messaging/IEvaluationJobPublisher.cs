
namespace TodoAnalyzer.Core.Messaging
{
    // Değerlendirme işi mesajını kuyruğa gönderen bileşen.
    public interface IEvaluationJobPublisher
    {
        // RabbitMQ mesajı aldığını onayladıktan sonra döner; gönderilemezse istisna fırlatır.
        Task PublishAsync(
            EvaluationJobMessage message,
            CancellationToken cancellationToken = default);
    }
}
