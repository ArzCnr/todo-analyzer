
namespace TodoAnalyzer.Core.Models
{
    public class EvaluationProgress
    {
        //Değerlendirme sürerken bildirilen anlık durum (arayüzdeki ilerleme çubuğu için).
        public string CurrentModel { get; set; } = "";

        // Toplam iş: kayıt sayısı x model sayısı.
        public int Total { get; set; }

        // Bitenler: atlanan + başarılı + başarısız.
        public int Processed { get; set; }

        public int Skipped { get; set; }

        public int Succeeded { get; set; }

        public int Failed { get; set; }
    }
}
