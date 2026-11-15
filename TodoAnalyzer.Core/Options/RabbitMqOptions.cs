
namespace TodoAnalyzer.Core.Options
{
    public class RabbitMqOptions
    {
        // appsettings.json içindeki "RabbitMq" bölümüne karşılık gelir.
        public const string SectionName = "RabbitMq";

        //Varsayılanlar, Docker'da çalışan yerel RabbitMQ konteyneriyle uyumludur.
        public string HostName { get; set; } = "localhost";

        // AMQP portu (docker run -p 5672:5672).
        public int Port { get; set; } = 5672;

        // guest/guest yalnızca yerel geliştirme içindir.
        public string UserName { get; set; } = "guest";

        public string Password { get; set; } = "guest";

        // Toplama işlerinin gönderildiği kuyruk.
        public string QueueName { get; set; } = "collection-jobs";

        // Toplu LLM değerlendirme işlerinin gönderildiği kuyruk.
        public string EvaluationQueueName { get; set; } = "evaluation-jobs";
    }
}
