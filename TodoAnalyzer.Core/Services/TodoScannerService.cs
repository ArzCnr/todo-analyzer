
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TodoAnalyzer.Core.Models;

namespace TodoAnalyzer.Core.Services
{
    public class TodoScannerService
    {
        private static readonly Regex MarkerRegex = new(
            @"\b(TODO|FIXME)\b\s*:?\s*(.*)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public TodoDataset ScanProject(
            string sourcePath,
            string projectName)
        {
            var dataset = new TodoDataset
            {
                Project = projectName
            };

            if (!Directory.Exists(sourcePath))
            {
                return dataset;
            }

            var files = Directory.GetFiles(
                sourcePath,
                "*.cs",
                SearchOption.AllDirectories);

            foreach (var file in files)
            {
                var relativePath = Path.GetRelativePath(
                    sourcePath, file);

                if (relativePath.Split(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar)
                    .Any(part => part is "bin" or "obj" or ".git"))
                {
                    continue;
                }

                try
                {
                    ScanFile(file, relativePath, dataset);
                }
                catch (IOException)
                {
                    // Okunamayan dosyayı atla.
                    continue;
                }
                catch (UnauthorizedAccessException)
                {
                    // Erişim izni olmayan dosyayı atla.
                    continue;
                }
            }

            return dataset;
        }

        private void ScanFile(
            string file,
            string relativePath,
            TodoDataset dataset)
        {
            var source = File.ReadAllText(file);
            var lines = File.ReadAllLines(file);

            var syntaxTree = CSharpSyntaxTree.ParseText(source);
            var root = syntaxTree.GetRoot();

            // Yalnızca gerçek C# yorumlarını incele.
            var comments = root.DescendantTrivia(
                descendIntoTrivia: true);

            foreach (var comment in comments)
            {
                var kind = comment.Kind();

                if (kind != SyntaxKind.SingleLineCommentTrivia
                    && kind != SyntaxKind.MultiLineCommentTrivia
                    && kind != SyntaxKind.SingleLineDocumentationCommentTrivia
                    && kind != SyntaxKind.MultiLineDocumentationCommentTrivia)
                {
                    continue;
                }

                var commentText = comment.ToString();

                int startLine = syntaxTree
                    .GetLineSpan(comment.Span)
                    .StartLinePosition.Line;

                var commentLines = commentText.Split(
                    new[] { "\r\n", "\n", "\r" },
                    StringSplitOptions.None);

                for (int j = 0; j < commentLines.Length; j++)
                {
                    var lineText = commentLines[j];

                    foreach (Match match in MarkerRegex.Matches(lineText))
                    {
                        var type = match.Groups[1]
                            .Value.ToUpperInvariant();

                        var text = match.Groups[2].Value.Trim();

                        // Çok satırlı yorumun kapanış işaretini çıkar.
                        if (text.EndsWith("*/", StringComparison.Ordinal))
                        {
                            text = text[..^2].TrimEnd();
                        }

                        int lineIndex = startLine + j;

                        if (lineIndex < 0 || lineIndex >= lines.Length)
                        {
                            continue;
                        }

                        int contextStart = Math.Max(0, lineIndex - 3);
                        int contextEnd = Math.Min(
                            lines.Length - 1, lineIndex + 3);

                        var context = string.Join(
                            Environment.NewLine,
                            lines.Skip(contextStart)
                                .Take(contextEnd - contextStart + 1));

                        dataset.Items.Add(new TodoItem
                        {
                            Id = dataset.Items.Count + 1,
                            Type = type,
                            File = relativePath,
                            Line = lineIndex + 1,
                            Text = text,
                            Context = context,
                            StartLine = contextStart + 1,
                            EndLine = contextEnd + 1
                        });
                    }
                }
            }
        }
    }
}
