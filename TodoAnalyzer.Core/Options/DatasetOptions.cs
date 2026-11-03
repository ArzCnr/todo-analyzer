
namespace TodoAnalyzer.Core.Options
{
    public class DatasetOptions
    {
        // appsettings.json içindeki "Dataset" bölümüne karşılık gelir.
        public const string SectionName = "Dataset";

        //Veri setinin (ThesisData) kök klasörü. Göreli verilirse uygulamanın ContentRoot klasörüne göre çözülür.
        public string RootPath { get; set; } = "ThesisData";
    }
}
