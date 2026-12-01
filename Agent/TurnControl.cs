using BonsaiAgent.Domain;
using BonsaiAgent.Llm;
using BonsaiAgent.Logging;

namespace BonsaiAgent.Agent;

internal sealed class TurnControl
{
    public readonly record struct Next(bool Stop, bool RetrySameRequest, string? ContinueStage);

    public int JsonFailures;
    public int EmptyStops;
    public int StopsWithoutWrite;
    public int BriefCloses;
    public int ConsecutiveBrowserFailures;
    public bool WroteFiles;

    public Next OnMalformed(MalformedToolCallException ex, List<ChatMessage> messages, AgentRun run, LogHub logs)
    {
        JsonFailures++;
        logs.Write("agente", $"Tool call com JSON incompleto ({JsonFailures}). {Transcript.Preview(ex.Fragment ?? ex.Message, 180)}");

        // A primeira falha só repete: a amostragem do modelo costuma fechar o JSON na segunda.
        if (JsonFailures == 1)
        {
            logs.Write("agente", "Repetindo a mesma requisição.");
            return new Next(false, true, null);
        }

        if (JsonFailures >= 3)
        {
            run.AddStep("JSON da ferramenta incompleto", "blocked");
            run.Pause("A chamada de ferramenta veio com JSON incompleto e as novas tentativas também falharam. O progresso até aqui foi salvo. Use Retomar objetivo para continuar deste ponto.");
            logs.Write("agente", $"Run {run.Id[..8]} pausada: JSON de tool call incompleto.");
            return new Next(true, false, null);
        }

        messages.Add(new ChatMessage { Role = "user", Content = Transcript.RecoveryHint(ex.Fragment) });
        run.SaveTranscript(messages);
        logs.Write("agente", "Pedido ao modelo para refazer a chamada com JSON válido e barras normais.");
        return new Next(false, false, null);
    }

    public Next OnAssistantText(
        ChatMessage msg,
        List<ChatMessage> messages,
        Conversation conversation,
        AgentRun run,
        ChatMessage userMsg,
        LogHub logs)
    {
        var answer = msg.Content?.Trim();
        if (string.IsNullOrEmpty(answer))
        {
            messages.RemoveAt(messages.Count - 1);
            EmptyStops++;
            logs.Write("agente", $"Resposta vazia ({EmptyStops}), sem texto e sem ferramenta.");

            // A primeira falha só repete: a amostragem do modelo costuma responder na segunda.
            if (EmptyStops == 1)
            {
                logs.Write("agente", "Repetindo a mesma requisição.");
                return new Next(false, true, "repetindo, a resposta anterior veio vazia");
            }

            if (EmptyStops >= 3)
            {
                run.AddStep("Resposta vazia", "blocked");
                run.Pause("O modelo encerrou sem texto e sem ferramenta, e as novas tentativas também vieram vazias. O progresso até aqui foi salvo. Use Retomar objetivo para continuar deste ponto.");
                logs.Write("agente", $"Run {run.Id[..8]} pausada: resposta vazia.");
                return new Next(true, false, null);
            }

            Transcript.AddContinuation(messages, KnownProblems.EmptyAnswer());
            run.SaveTranscript(messages);
            logs.Write("agente", "Pedido ao modelo para continuar o objetivo com a próxima ferramenta.");
            return new Next(false, false, "continuando, a resposta anterior veio vazia");
        }

        EmptyStops = 0;
        var needsFiles = ObjectiveKind.NeedsFiles(run.Objective);
        if (!WroteFiles && needsFiles)
        {
            StopsWithoutWrite++;
            logs.Write("agente", $"Texto sem gravação ({StopsWithoutWrite}). {Transcript.Preview(answer, 180)}");
            if (StopsWithoutWrite >= 3)
            {
                run.AddStep("Gravação ainda não feita", "blocked");
                run.Pause("O objetivo pede criar ou alterar arquivos e nenhuma gravação teve sucesso. O modelo encerrou em texto mesmo depois do aviso. O progresso até aqui foi salvo. Use Retomar objetivo para continuar deste ponto.");
                logs.Write("agente", $"Run {run.Id[..8]} pausada: nenhuma gravação.");
                return new Next(true, false, null);
            }

            Transcript.AddContinuation(messages, KnownProblems.FilesNotWritten());
            run.SaveTranscript(messages);
            logs.Write("agente", "Pedido ao modelo para gravar o próximo arquivo antes de encerrar.");
            return new Next(false, false, "continuando, ainda falta gravar arquivos");
        }

        if (WroteFiles && needsFiles && answer.Length < 120 && BriefCloses < 1)
        {
            BriefCloses++;
            logs.Write("agente", "Encerramento curto demais para um pedido de arquivos. " + Transcript.Preview(answer, 180));
            Transcript.AddContinuation(messages, KnownProblems.BriefClose());
            run.SaveTranscript(messages);
            return new Next(false, false, "continuando, a resposta não fechou o objetivo");
        }

        conversation.History.Add(userMsg);
        conversation.History.Add(new ChatMessage { Role = "assistant", Content = answer });
        // Mantém histórico enxuto na conversa (últimas 12 mensagens) para não estourar o contexto entre turnos.
        if (conversation.History.Count > 12)
            conversation.History.RemoveRange(0, conversation.History.Count - 12);

        run.Complete(answer);
        conversation.Touch();
        logs.Write("agente", $"Run {run.Id[..8]} concluída.");
        return new Next(true, false, null);
    }
}
