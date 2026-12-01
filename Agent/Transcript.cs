using BonsaiAgent.Domain;

namespace BonsaiAgent.Agent;

internal static class Transcript
{
    public static void CloseOpenToolCalls(List<ChatMessage> messages)
    {
        var start = -1;
        for (var i = messages.Count - 1; i >= 0; i--)
        {
            var message = messages[i];
            if (message.Role == "assistant" && message.ToolCalls is { Count: > 0 })
            {
                start = i;
                break;
            }
            if (message.Role is "user" or "assistant") break;
        }
        if (start < 0 || messages[start].ToolCalls is not { } calls) return;

        var answered = new HashSet<string>(StringComparer.Ordinal);
        for (var i = start + 1; i < messages.Count; i++)
        {
            if (messages[i].Role == "tool" && messages[i].ToolCallId is { } id)
                answered.Add(id);
        }

        foreach (var call in calls)
        {
            if (string.IsNullOrEmpty(call.Id) || answered.Contains(call.Id)) continue;
            messages.Add(new ChatMessage
            {
                Role = "tool",
                ToolCallId = call.Id,
                Content = "ERRO: execução interrompida antes desta ferramenta terminar. Pode chamá-la de novo."
            });
        }
    }

    public static bool IsFileChange(string name, string? arguments)
    {
        if (name is "write_file" or "edit_file" or "create_folder" or "delete_file") return true;
        if (name != "run_command" || string.IsNullOrWhiteSpace(arguments)) return false;

        // Só um comando que grava arquivo conta. Listar, ler ou compilar deixa o pedido aberto.
        var command = arguments.ToLowerInvariant();
        string[] writes =
        [
            "set-content", "add-content", "out-file", "new-item", "copy-item", "move-item", "remove-item",
            "mkdir", "ni ", "ri ", "del ", "rm ", "robocopy", "xcopy", "tee-object"
        ];
        if (writes.Any(command.Contains)) return true;

        var redirected = command.Replace("2>&1", "", StringComparison.Ordinal).Replace("*>&1", "", StringComparison.Ordinal);
        return redirected.Contains('>');
    }

    public static bool HasFileChange(IEnumerable<ChatMessage> messages)
    {
        var pending = new Dictionary<string, (string Name, string Arguments)>(StringComparer.Ordinal);
        foreach (var message in messages)
        {
            if (message.Role == "assistant" && message.ToolCalls is { Count: > 0 } calls)
            {
                foreach (var call in calls)
                {
                    if (!string.IsNullOrEmpty(call.Id))
                        pending[call.Id] = (call.Function.Name, call.Function.Arguments);
                }
            }
            else if (message.Role == "tool" && message.ToolCallId is { Length: > 0 } id && pending.Remove(id, out var call))
            {
                if (IsFileChange(call.Name, call.Arguments) &&
                    message.Content?.StartsWith("ERRO:", StringComparison.Ordinal) != true)
                    return true;
            }
        }
        return false;
    }

    public static void AddContinuation(List<ChatMessage> messages, string hint)
    {
        if (messages.Count > 0 &&
            messages[^1].Role == "user" &&
            messages[^1].Content?.Contains(KnownProblems.ContinueMark, StringComparison.Ordinal) == true)
        {
            messages[^1].Content = hint;
            return;
        }
        messages.Add(new ChatMessage { Role = "user", Content = hint });
    }

    public static string RecoveryHint(string? fragment)
    {
        var hint = """
            A última chamada de ferramenta não foi executada: o JSON dos argumentos chegou incompleto (string sem fechar).
            Refaça uma única chamada com JSON completo e válido.
            Caminhos com barra normal, por exemplo C:/GitHub/pasta/arquivo.cs. Não use barra invertida.
            Não corte caminho nem texto no meio. Se o conteúdo for grande, divida em mais de um write_file ou edit_file.
            """;
        if (string.IsNullOrWhiteSpace(fragment)) return hint;
        var shown = fragment.Length <= 180 ? fragment : fragment[..180] + "…";
        return hint + "\nTrecho que o servidor conseguiu ler: " + shown;
    }

    public static string Preview(string s, int max) =>
        s.Length <= max ? s.Replace('\n', ' ') : s[..max].Replace('\n', ' ') + "…";
}
