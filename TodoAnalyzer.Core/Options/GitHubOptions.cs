
namespace TodoAnalyzer.Core.Options
{
    public class GitHubOptions
    {
        // appsettings.json / user-secrets içindeki "GitHub" bölümüne karşılık gelir.
        public const string SectionName = "GitHub";

        //İsteğe bağlı kişisel erişim token'ı. Boşsa istekler token'sız gönderilir.
        public string? Token { get; set; }
    }
}
