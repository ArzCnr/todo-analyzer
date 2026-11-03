namespace TodoAnalyzer.Core.Models
{
    public class TodoItem
    {
        public int Id { get; set; }

        public string Type { get; set; } = "";

        public string File { get; set; } = "";

        public int Line { get; set; }

        public string Text { get; set; } = "";

        public string Context { get; set; } = "";

        public int StartLine { get; set; }

        public int EndLine { get; set; }
    }
}
