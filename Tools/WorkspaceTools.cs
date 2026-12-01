using System.Text.Json;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Tools;

// Ferramentas do agente:
// - Qualquer acesso a arquivos/pastas/comandos exige que o caminho esteja dentro de um diretório permitido.
// - Leitura e listagem são sempre paginadas para não estourar a janela de contexto do Bonsai.
public sealed class WorkspaceTools
{
    private readonly ContextDirsStore _allowedDirs;
    private readonly WorkspaceFileTools _files;
    private readonly WorkspaceSearch _search;
    private readonly WorkspaceCommands _commands;

    public WorkspaceTools(ContextDirsStore allowedDirs, IHttpClientFactory factory)
    {
        _allowedDirs = allowedDirs;
        var paths = new AllowedPath(allowedDirs);
        _files = new WorkspaceFileTools(paths);
        _search = new WorkspaceSearch(paths);
        _commands = new WorkspaceCommands(paths, factory);
    }

    public IReadOnlyList<object> Definitions { get; } =
    [
        ToolSchema.Function("list_allowed_dirs", "Lista os diretórios de contexto permitidos pelo usuário.", new { }),
        ToolSchema.Function("list_files", "Lista arquivos e pastas de um diretório permitido (paginado).",
            new
            {
                path = ToolSchema.String("Caminho do diretório (absoluto ou relativo ao 1º diretório permitido)." + WorkspaceLimits.PathHint),
                page = ToolSchema.Integer("Número da página (padrão 1)."),
                page_size = ToolSchema.Integer("Itens por página (padrão 100, máximo 200).")
            }, "path"),
        ToolSchema.Function("search_in_files", "Busca um termo de texto em arquivos dentro de um diretório permitido, retornando arquivo e número da linha.",
            new
            {
                path = ToolSchema.String("Diretório permitido onde buscar." + WorkspaceLimits.PathHint),
                query = ToolSchema.String("Texto a procurar (não diferencia maiúsculas/minúsculas)."),
                max_results = ToolSchema.Integer("Máximo de ocorrências (padrão 40, máximo 100).")
            }, "path", "query"),
        ToolSchema.Function("read_file", "Lê um arquivo de texto DE FORMA PAGINADA por linhas. Nunca leia tudo de uma vez em arquivos grandes.",
            new
            {
                path = ToolSchema.String("Caminho do arquivo dentro de um diretório permitido." + WorkspaceLimits.PathHint),
                start_line = ToolSchema.Integer("Linha inicial (1-based, padrão 1)."),
                max_lines = ToolSchema.Integer("Quantidade de linhas a ler (padrão 150, máximo 300).")
            }, "path"),
        ToolSchema.Function("create_folder", "Cria uma pasta dentro de um diretório permitido.",
            new { path = ToolSchema.String("Caminho da pasta." + WorkspaceLimits.PathHint) }, "path"),
        ToolSchema.Function("write_file", "Cria ou sobrescreve um arquivo de texto dentro de um diretório permitido. Para arquivos grandes, grave em partes menores para o JSON não ser cortado.",
            new { path = ToolSchema.String("Caminho do arquivo." + WorkspaceLimits.PathHint), content = ToolSchema.String("Conteúdo completo do arquivo.") }, "path", "content"),
        ToolSchema.Function("edit_file", "Substitui um trecho exato em um arquivo existente dentro de um diretório permitido.",
            new
            {
                path = ToolSchema.String("Caminho do arquivo." + WorkspaceLimits.PathHint),
                old_text = ToolSchema.String("Trecho exato atual a substituir."),
                new_text = ToolSchema.String("Novo texto.")
            }, "path", "old_text", "new_text"),
        ToolSchema.Function("delete_file", "Apaga um arquivo dentro de um diretório permitido.",
            new { path = ToolSchema.String("Caminho do arquivo a apagar." + WorkspaceLimits.PathHint) }, "path"),
        ToolSchema.Function("fetch_url", "Baixa uma página web e devolve o texto limpo (sem HTML).",
            new { url = ToolSchema.String("URL completa começando com http:// ou https://") }, "url"),
        ToolSchema.Function("run_command", "Executa um comando PowerShell dentro de um diretório permitido.",
            new
            {
                command = ToolSchema.String("Comando PowerShell."),
                working_dir = ToolSchema.String("Diretório permitido onde executar (opcional; usa o 1º permitido se omitido)." + WorkspaceLimits.PathHint)
            }, "command"),
    ];

    public async Task<string> ExecuteAsync(string name, string argsJson, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson);
        var args = doc.RootElement;

        return name switch
        {
            "list_allowed_dirs" => ListAllowedDirs(),
            "list_files" => _files.ListFiles(
                ToolSchema.RequiredString(args, "path"),
                ToolSchema.OptionalInt(args, "page", 1),
                ToolSchema.OptionalInt(args, "page_size", 100)),
            "search_in_files" => _search.Search(
                ToolSchema.RequiredString(args, "path"),
                ToolSchema.RequiredString(args, "query"),
                ToolSchema.OptionalInt(args, "max_results", 40)),
            "read_file" => _files.ReadFilePaged(
                ToolSchema.RequiredString(args, "path"),
                ToolSchema.OptionalInt(args, "start_line", 1),
                ToolSchema.OptionalInt(args, "max_lines", WorkspaceLimits.DefaultReadLines)),
            "create_folder" => _files.CreateFolder(ToolSchema.RequiredString(args, "path")),
            "write_file" => _files.WriteFile(
                ToolSchema.RequiredString(args, "path"),
                ToolSchema.RequiredString(args, "content")),
            "edit_file" => _files.EditFile(
                ToolSchema.RequiredString(args, "path"),
                ToolSchema.RequiredString(args, "old_text"),
                ToolSchema.RequiredString(args, "new_text")),
            "delete_file" => _files.DeleteFile(ToolSchema.RequiredString(args, "path")),
            "fetch_url" => await _commands.FetchUrl(ToolSchema.RequiredString(args, "url"), ct),
            "run_command" => await _commands.RunCommand(
                ToolSchema.RequiredString(args, "command"),
                ToolSchema.OptionalString(args, "working_dir"),
                ct),
            _ => throw new InvalidOperationException($"ferramenta desconhecida: {name}")
        };
    }

    private string ListAllowedDirs()
    {
        var dirs = _allowedDirs.List();
        return dirs.Length == 0
            ? "Nenhum diretório permitido configurado. Peça ao usuário para adicionar um diretório de contexto na interface."
            : string.Join("\n", dirs);
    }
}
