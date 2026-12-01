using BonsaiAgent.Domain;

namespace BonsaiAgent.Agent;

// Cada ferramenta já devolve uma página. O que estoura a janela é o pedido seguinte,
// que reenvia todas as páginas e o corpo inteiro de cada write_file/edit_file.
// Isto monta uma cópia do transcript que cabe no contexto: objetivo, trocas recentes
// e argumentos grandes substituídos por um resumo (o arquivo no disco continua valendo).
public static class PromptWindow
{
    public const int DefaultContextTokens = 16384;
    public const int CompletionTokens = 4096;
    private const int MarginTokens = 512;
    private const int NoteTokens = 90;

    public readonly record struct FitResult(List<ChatMessage> Messages, int DroppedRounds, int EstimatedTokens);

    public static int FitBudget(int contextTokens) =>
        Math.Max(2048, contextTokens - CompletionTokens - MarginTokens);

    public static int EstimateTokens(string? text) =>
        string.IsNullOrEmpty(text) ? 0 : (text.Length + 1) / 2;

    public static FitResult Fit(IReadOnlyList<ChatMessage> source, int budgetTokens)
    {
        budgetTokens = Math.Max(512, budgetTokens);
        if (source.Count == 0) return new FitResult([], 0, 0);

        var compacted = source.Select(CompactOutgoing).ToList();
        var system = compacted[0];
        // Histórico e o objetivo ficam. O que se corta são as rodadas de ferramenta, da mais antiga para a mais nova.
        var prefix = new List<ChatMessage>();
        var index = 1;
        for (; index < compacted.Count; index++)
        {
            var message = compacted[index];
            if (message.Role == "assistant" && message.ToolCalls is { Count: > 0 })
                break;
            prefix.Add(message);
        }

        var rounds = new List<List<ChatMessage>>();
        List<ChatMessage>? round = null;
        for (; index < compacted.Count; index++)
        {
            var message = compacted[index];
            if (round is null || message.Role != "tool")
            {
                round = [];
                rounds.Add(round);
            }
            round.Add(message);
        }

        ShrinkPrefix(prefix, Math.Max(200, budgetTokens - EstimateMessage(system) - NoteTokens));

        var kept = new List<List<ChatMessage>>();
        var used = EstimateMessage(system) + prefix.Sum(EstimateMessage);
        for (var i = rounds.Count - 1; i >= 0; i--)
        {
            var cost = rounds[i].Sum(EstimateMessage);
            var olderRemain = i > 0;
            var reserve = olderRemain ? NoteTokens : 0;
            if (used + cost + reserve <= budgetTokens)
            {
                kept.Add(rounds[i]);
                used += cost;
                continue;
            }

            if (kept.Count == 0)
            {
                var room = Math.Max(120, budgetTokens - used - reserve);
                kept.Add(ShrinkRound(rounds[i], room));
            }
            break;
        }

        kept.Reverse();
        var dropped = rounds.Count - kept.Count;
        var result = new List<ChatMessage> { system };
        result.AddRange(prefix);
        if (dropped > 0)
        {
            result.Add(new ChatMessage
            {
                Role = "user",
                Content = $"[contexto] {dropped} troca(s) antiga(s) saíram deste pedido para caber na janela do modelo. "
                          + "O que já foi gravado continua no disco. Releia só a página que for usar agora; não recarregue o projeto inteiro."
            });
        }
        foreach (var item in kept) result.AddRange(item);

        return new FitResult(result, dropped, result.Sum(EstimateMessage));
    }

    private static void ShrinkPrefix(List<ChatMessage> prefix, int budget)
    {
        if (prefix.Count == 0 || prefix.Sum(EstimateMessage) <= budget) return;

        for (var i = 0; i < prefix.Count; i++)
            prefix[i] = Copy(prefix[i]);

        while (prefix.Sum(EstimateMessage) > budget)
        {
            var targetIndex = prefix.Count - 1;
            var longest = prefix[targetIndex].Content?.Length ?? 0;
            for (var i = 0; i < prefix.Count - 1; i++)
            {
                var len = prefix[i].Content?.Length ?? 0;
                if (len > longest)
                {
                    longest = len;
                    targetIndex = i;
                }
            }
            var content = prefix[targetIndex].Content;
            if (content is not { Length: > 200 }) break;
            prefix[targetIndex].Content = content[..Math.Max(200, content.Length / 2)] + "\n…[cortado para caber na janela]";
        }
    }

    private static List<ChatMessage> ShrinkRound(List<ChatMessage> round, int room)
    {
        var copy = round.Select(m => Copy(m)).ToList();
        while (copy.Sum(EstimateMessage) > room)
        {
            var target = copy.MaxBy(m => m.Content?.Length ?? 0);
            if (target?.Content is not { Length: > 80 } content) break;
            var next = Math.Max(80, content.Length / 2);
            target.Content = content[..next] + "\n…[cortado para caber na janela]";
            if (next == 80) break;
        }
        return copy;
    }

    private static ChatMessage CompactOutgoing(ChatMessage message)
    {
        if (message.Role == "tool" && message.Content is { Length: > 8000 } content)
            return Copy(message, content[..6000] + $"\n…[cortado, {content.Length} caracteres]");

        if (message.ToolCalls is not { Count: > 0 } calls) return message;

        var changed = false;
        var compact = new List<ToolCall>(calls.Count);
        foreach (var call in calls)
        {
            var args = ArgumentCompactor.Compact(call.Function.Arguments);
            if (!string.Equals(args, call.Function.Arguments, StringComparison.Ordinal)) changed = true;
            compact.Add(new ToolCall
            {
                Id = call.Id,
                Type = call.Type,
                Function = new FunctionCall { Name = call.Function.Name, Arguments = args }
            });
        }
        return changed ? Copy(message, calls: compact) : message;
    }

    private static ChatMessage Copy(ChatMessage message, string? content = null, List<ToolCall>? calls = null, bool keepContent = true) => new()
    {
        Role = message.Role,
        Content = content ?? (keepContent ? message.Content : null),
        ToolCallId = message.ToolCallId,
        ToolCalls = calls ?? message.ToolCalls
    };

    private static int EstimateMessage(ChatMessage message)
    {
        var tokens = 8 + EstimateTokens(message.Content) + EstimateTokens(message.ToolCallId);
        if (message.ToolCalls is null) return tokens;
        foreach (var call in message.ToolCalls)
            tokens += 8 + EstimateTokens(call.Id) + EstimateTokens(call.Function.Name) + EstimateTokens(call.Function.Arguments);
        return tokens;
    }
}
