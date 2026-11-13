
namespace TodoAnalyzer.Core.Llm
{
    public class OllamaModelInfo
    {
        //Değerlendirmede kullanılan modelin kesin kimliği. Digest, model dosyasının özetidir;
        //aynı ad (ör. llama3.1:latest) ileride farklı bir dosyayı gösterse bile hangisinin kullanıldığı bilinir.
        public string Name { get; set; } = "";

        public string Digest { get; set; } = "";

        public long SizeBytes { get; set; }

        public string? Family { get; set; }

        public string? ParameterSize { get; set; }

        public string? QuantizationLevel { get; set; }
    }
}
