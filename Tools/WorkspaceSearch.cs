namespace BonsaiAgent.Tools;

internal sealed class WorkspaceSearch(AllowedPath paths)
{
    public string Search(string path, string query, int maxResults)
    {
        var full = paths.Resolve(path);
        if (!Directory.Exists(full)) return $"ERRO: pasta não existe: {full}";
        if (string.IsNullOrWhiteSpace(query)) return "ERRO: query vazia";

        maxResults = Math.Clamp(maxResults, 1, 100);
        var hits = new List<string>();
        var hitChars = 0;

        foreach (var file in WorkspaceEnumeration.Walk(full, includeDirs: false))
        {
            if (hits.Count >= maxResults) break;
            try
            {
                var info = new FileInfo(file);
                if (info.Length > 2 * 1024 * 1024) continue; // ignora arquivos > 2MB

                var lineNo = 0;
                foreach (var line in File.ReadLines(file))
                {
                    lineNo++;
                    if (line.Contains(query, StringComparison.OrdinalIgnoreCase))
                    {
                        var snippet = line.Trim();
                        if (snippet.Length > 160) snippet = snippet[..160] + "…";
                        var hit = $"{Path.GetRelativePath(full, file)}:{lineNo}: {snippet}";
                        if (hitChars + hit.Length > WorkspaceLimits.MaxPageChars) { maxResults = hits.Count; break; }
                        hits.Add(hit);
                        hitChars += hit.Length + 1;
                        if (hits.Count >= maxResults) break;
                    }
                }
            }
            catch { }
        }

        return hits.Count == 0
            ? $"Nenhuma ocorrência de '{query}' em {full}."
            : $"Encontradas {hits.Count} ocorrências (limite {maxResults}):\n" + string.Join("\n", hits);
    }
}
