
using TodoAnalyzer.Core.Models;

namespace TodoAnalyzer.Core.Llm
{
    // Pilot denemeden sonra dondurulan prompt. Metin değişirse Version da değişmeli;
    // her sonuç hangi prompt sürümüyle üretildiğini bu değerle saklar.
    public static class TodoEvaluationPrompt
    {
        // v2: "Technical Debt" kategorisi "Maintainability" olarak yeniden adlandırıldı.
        // Tüm yorumlar zaten teknik borç (SATD) kabul edildiği için alt türlerden birine
        // yine "teknik borç" demek çelişkiliydi. Kategori tanımı değişmedi.
        public const string Version = "v2";

        public static readonly string[] Categories =
            { "Security", "Bug", "Data Integrity", "Performance", "Maintainability", "Feature" };

        // Sıralı ölçek: Low < Medium < High < Critical (ağırlıklı Kappa için sıra önemli).
        public static readonly string[] Priorities =
            { "Low", "Medium", "High", "Critical" };

        // Sondaki boş satır bilerek: pilotta gönderilen metin de satır sonuyla bitiyordu.
        // Satır sonları "\n"e normalize edilir; kaynak dosya CRLF'ye çevrilse bile modele giden metin değişmez.
        public static readonly string SystemMessage = """
            You are a senior software engineer reviewing TODO and FIXME comments in C# projects.
            Assess how important it is to address each comment, based on the comment text and the surrounding code.

            First explain your reasoning briefly, then choose a category and a priority.

            Categories
            Choose the category by the underlying concern or risk, not by the kind of code change needed
            (e.g. replacing an API call to close a security gap is Security, not Maintainability).

            Security       - access control, permissions, secrets, input validation, vulnerabilities
            Bug            - incorrect behavior, possible crash or exception, null handling, wrong results
            Data Integrity - data loss, corruption, inconsistent or unsaved state, missing cleanup of stored data
            Performance    - speed, memory usage, scalability
            Maintainability - code structure, API design, cleanup, tests or documentation, without changing behavior
            Feature        - missing or incomplete functionality

            Priority
            Low      - cosmetic, naming, personal note or minor cleanup; no impact on behavior
            Medium   - maintainability concern, missing non-critical feature, or rare unhandled edge case
            High     - likely bug, incorrect behavior in some cases, or noticeable performance problem
            Critical - security vulnerability, data loss or corruption, crash, or wrong results in common paths

            Respond only with JSON.

            """.ReplaceLineEndings("\n");

        // Her kayıt için doldurulan user mesajı.
        // Kod bağlamı tarayıcıda Environment.NewLine ile birleştirildiği için o da "\n"e normalize edilir.
        public static string BuildUserMessage(string project, TodoItem item)
        {
            var comment = string.IsNullOrWhiteSpace(item.Text) ? "(empty)" : item.Text;

            return $"""
                Project: {project}
                File: {item.File} (line {item.Line})
                Type: {item.Type}
                Comment: {comment}
                Code context:
                {item.Context}
                """.ReplaceLineEndings("\n");
        }

        // Ollama "format" alanı. Alan sırası bilerek: önce gerekçe, sonra kategori, sonra öncelik.
        public static object ResponseSchema { get; } = new
        {
            type = "object",
            properties = new
            {
                rationale = new { type = "string" },
                category = new { type = "string", @enum = Categories },
                priority = new { type = "string", @enum = Priorities }
            },
            required = new[] { "rationale", "category", "priority" }
        };
    }
}
