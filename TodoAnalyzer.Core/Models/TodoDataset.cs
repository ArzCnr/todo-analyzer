namespace TodoAnalyzer.Core.Models
{
    public class TodoDataset
    {
        public string Project { get; set; } = "";

        public List<TodoItem> Items { get; set; } = new();
    }
}
