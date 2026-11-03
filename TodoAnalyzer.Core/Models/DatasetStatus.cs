namespace TodoAnalyzer.Core.Models
{
    public class DatasetStatus
    {
        //Veri seti kullanima hazir mi
        public bool IsReady { get; set; }

        //Kaç proje seçilmiş
        public int SelectedProjectCount { get; set; }

        //Kullaniciya gosterilecek mesaj
        public string Message { get; set; } = "";

    }
}
