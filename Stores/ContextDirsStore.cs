using System.Text.Json;

namespace BonsaiAgent.Stores;

// Diretórios onde o agente tem permissão para ler, criar, editar e apagar arquivos.
public class ContextDirsStore
{
    private readonly object _lock = new();
    private readonly string _filePath;
    private List<string> _dirs;

    public ContextDirsStore(IHostEnvironment env)
    {
        _filePath = Path.Combine(env.ContentRootPath, "context-dirs.json");
        _dirs = Load();
    }

    public string[] List()
    {
        lock (_lock) return [.. _dirs];
    }

    public string Add(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            throw new ArgumentException("Informe um caminho de diretório.");

        var full = Path.GetFullPath(rawPath.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Directory.Exists(full))
            throw new DirectoryNotFoundException($"Diretório não encontrado: {full}");

        lock (_lock)
        {
            if (!_dirs.Any(d => string.Equals(d, full, StringComparison.OrdinalIgnoreCase)))
            {
                _dirs.Add(full);
                Save();
            }
        }
        return full;
    }

    public bool Remove(string rawPath)
    {
        var full = Path.GetFullPath(rawPath.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        lock (_lock)
        {
            var removed = _dirs.RemoveAll(d => string.Equals(d, full, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed) Save();
            return removed;
        }
    }

    public bool IsAllowed(string fullPath)
    {
        var norm = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        lock (_lock)
        {
            foreach (var dir in _dirs)
            {
                if (string.Equals(norm, dir, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (norm.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    private List<string> Load()
    {
        try
        {
            if (File.Exists(_filePath))
                return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_filePath)) ?? [];
        }
        catch { }
        return [];
    }

    private void Save()
    {
        File.WriteAllText(_filePath, JsonSerializer.Serialize(_dirs, new JsonSerializerOptions { WriteIndented = true }));
    }
}
