using System.Text;

namespace BonsaiAgent.Tools;

internal sealed class WorkspaceFileTools(AllowedPath paths)
{
    public string ListFiles(string path, int page, int pageSize)
    {
        var full = paths.Resolve(path);
        if (!Directory.Exists(full)) return $"ERRO: pasta não existe: {full}";

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var all = WorkspaceEnumeration.Walk(full, includeDirs: true).ToList();
        var skip = (page - 1) * pageSize;
        var slice = all.Skip(skip).Take(pageSize).Select(item => Path.GetRelativePath(full, item)).ToList();
        var shown = new List<string>();
        var chars = 0;
        foreach (var item in slice)
        {
            if (chars + item.Length + 1 > WorkspaceLimits.MaxPageChars)
                break;
            shown.Add(item);
            chars += item.Length + 1;
        }
        var hasMore = skip + shown.Count < all.Count;

        var sb = new StringBuilder();
        sb.AppendLine($"dir={full} | page={page} | showing={shown.Count} de {all.Count} | has_more={hasMore}");
        if (shown.Count == 0) sb.AppendLine("(vazio)");
        else foreach (var item in shown) sb.AppendLine(item);
        return sb.ToString().TrimEnd();
    }

    public string ReadFilePaged(string path, int startLine, int maxLines)
    {
        var full = paths.Resolve(path);
        if (!File.Exists(full)) return $"ERRO: arquivo não existe: {full}";

        startLine = Math.Max(1, startLine);
        maxLines = Math.Clamp(maxLines, 1, WorkspaceLimits.MaxReadLines);

        var totalLines = 0;
        var sb = new StringBuilder();
        var shownStart = startLine;
        var shownEnd = startLine - 1;
        var cutByChars = false;

        foreach (var line in File.ReadLines(full))
        {
            totalLines++;
            if (totalLines < startLine) continue;
            if (shownEnd - shownStart + 1 >= maxLines) continue;

            var formatted = $"{totalLines}: {line}\n";
            if (sb.Length + formatted.Length > WorkspaceLimits.MaxPageChars)
            {
                cutByChars = true;
                continue;
            }

            sb.Append(formatted);
            shownEnd = totalLines;
        }

        if (totalLines == 0) return $"file={full} | total_lines=0 (arquivo vazio)";
        if (startLine > totalLines) return $"ERRO: start_line={startLine} é maior que total_lines={totalLines}";

        var hasMore = shownEnd < totalLines;
        var header = new StringBuilder();
        header.Append($"file={full} | lines={shownStart}-{shownEnd} de {totalLines} | has_more={hasMore}");
        if (hasMore) header.Append($" | next_start_line={shownEnd + 1}");
        if (cutByChars) header.Append(" | (página cortada pelo limite de caracteres)");
        header.AppendLine();
        header.Append(sb);
        return header.ToString().TrimEnd();
    }

    public string CreateFolder(string path)
    {
        var full = paths.Resolve(path);
        Directory.CreateDirectory(full);
        return $"pasta criada: {full}";
    }

    public string WriteFile(string path, string content)
    {
        var full = paths.Resolve(path);
        var parent = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        File.WriteAllText(full, content);
        return $"arquivo gravado: {full} ({content.Length} caracteres)";
    }

    public string EditFile(string path, string oldText, string newText)
    {
        var full = paths.Resolve(path);
        if (!File.Exists(full)) return $"ERRO: arquivo não existe: {full}";

        var current = File.ReadAllText(full);
        var idx = current.IndexOf(oldText, StringComparison.Ordinal);
        if (idx < 0) return $"ERRO: trecho não encontrado em {full}";

        var updated = string.Concat(current.AsSpan(0, idx), newText, current.AsSpan(idx + oldText.Length));
        File.WriteAllText(full, updated);
        return $"arquivo editado: {full}";
    }

    public string DeleteFile(string path)
    {
        var full = paths.Resolve(path);
        if (!File.Exists(full)) return $"ERRO: arquivo não existe: {full}";
        File.Delete(full);
        return $"arquivo apagado: {full}";
    }
}
