using BonsaiAgent.Stores;

namespace BonsaiAgent.Tools;

internal static class WorkspaceLimits
{
    public const int DefaultReadLines = 150;
    public const int MaxReadLines = 300;
    public const int MaxPageChars = 6_000;
    public const string PathHint = " Use barra normal (C:/pasta/arquivo) ou caminho relativo; nunca barra invertida, porque ela quebra o JSON.";
}

internal sealed class AllowedPath(ContextDirsStore allowedDirs)
{
    public string[] List() => allowedDirs.List();

    // Resolve o caminho e garante que está dentro de um dos diretórios permitidos.
    public string Resolve(string path)
    {
        var dirs = allowedDirs.List();
        if (dirs.Length == 0)
            throw new UnauthorizedAccessException(
                "Nenhum diretório de contexto permitido. Adicione ao menos um diretório na interface antes de acessar arquivos.");

        var full = Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(Path.Combine(dirs[0], path));

        if (!allowedDirs.IsAllowed(full))
            throw new UnauthorizedAccessException(
                $"Acesso negado: '{full}' está fora dos diretórios permitidos ({string.Join(", ", dirs)}).");

        return full;
    }
}
