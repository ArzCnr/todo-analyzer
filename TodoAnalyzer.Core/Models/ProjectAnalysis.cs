namespace TodoAnalyzer.Core.Models
{
    public class ProjectAnalysis
    {
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
        public int Stars { get; set; }
        public int SizeKb { get; set; }
        public int CsFileCount { get; set; }
        public int TodoCount { get; set; }
        public int FixmeCount { get; set; }
        public int TotalTodoFixme { get; set; }
    }
}
