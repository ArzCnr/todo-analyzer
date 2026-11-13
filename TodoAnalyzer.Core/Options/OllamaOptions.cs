
namespace TodoAnalyzer.Core.Options
{
    public class OllamaOptions
    {
        // appsettings.json içindeki "Ollama" bölümüne karşılık gelir.
        public const string SectionName = "Ollama";

        // Yerel Ollama sunucusu.
        public string BaseUrl { get; set; } = "http://localhost:11434";

        //Karşılaştırılacak modeller; değerlendirme bu sırayla, model model yapılır.
        //Varsayılan bilerek boş: configuration binder listeye ekleme yapar, varsayılan
        //değerler olsaydı appsettings'teki modellerle birleşip her model iki kez çalışırdı.
        public List<string> Models { get; set; } = new();

        // Tekrar üretilebilirlik için sabit değerler.
        public double Temperature { get; set; } = 0;

        public int Seed { get; set; } = 42;

        // Tek bir çağrının en fazla süresi (ilk çağrıda model yükleme süresi de dahil).
        public int RequestTimeoutSeconds { get; set; } = 120;
    }
}
