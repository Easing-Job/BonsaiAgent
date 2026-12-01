using BonsaiAgent.Domain;
using BonsaiAgent.Gpu;
using BonsaiAgent.Llm;
using BonsaiAgent.Logging;
using BonsaiAgent.Stores;
using BonsaiAgent.Tools;

namespace BonsaiAgent.Agent;

internal sealed class AgentLoop(
    ContextChat chat,
    WorkspaceTools tools,
    BrowserTools browser,
    ContextDirsStore allowedDirs,
    LogHub logs,
    GpuThermalGuard gpu,
    ExecutionGate gate)
{
    public async Task RunAsync(Conversation conversation, AgentRun run, CancellationTokenSource cts)
    {
        var ct = cts.Token;
        var resuming = run.HasTranscript;
        logs.Write("agente", resuming
            ? $"Run {run.Id[..8]} retomada do ponto salvo: {Transcript.Preview(run.Objective, 120)}"
            : $"Run {run.Id[..8]} iniciada: {Transcript.Preview(run.Objective, 120)}");
        run.MarkRunning();

        // System prompt é refeito a cada execução (diretórios permitidos podem mudar).
        // O restante vem do ponto salvo, para pausa, erro ou retomada não recomeçarem o objetivo.
        var messages = new List<ChatMessage> { new() { Role = "system", Content = SystemPrompt.Build(allowedDirs.List()) } };
        var userMsg = new ChatMessage { Role = "user", Content = run.Objective };
        if (resuming)
            messages.AddRange(run.CopyTranscript());
        else
        {
            messages.AddRange(conversation.History);
            messages.Add(userMsg);
        }

        var guards = new TurnControl { WroteFiles = Transcript.HasFileChange(messages) };
        string? continueStage = null;

        try
        {
            for (var turn = 1; ; turn++)
            {
                ct.ThrowIfCancellationRequested();
                await gpu.WaitUntilCoolAsync(gate.SetStage, ct);
                gate.SetStage(continueStage ?? $"Turno {turn} · aguardando Bonsai…");
                continueStage = null;
                logs.Write("agente", $"Turno {turn}: consultando modelo");

                ChatMessage msg;
                try
                {
                    msg = await chat.SendAsync(messages, gate.SetStage, ct);
                }
                catch (MalformedToolCallException ex)
                {
                    var next = guards.OnMalformed(ex, messages, run, logs);
                    if (next.Stop) return;
                    if (next.RetrySameRequest) turn--;
                    continueStage = next.ContinueStage;
                    continue;
                }

                guards.JsonFailures = 0;
                msg.Role = "assistant";
                messages.Add(msg);

                if (msg.ToolCalls is not { Count: > 0 } calls)
                {
                    var next = guards.OnAssistantText(msg, messages, conversation, run, userMsg, logs);
                    if (next.Stop) return;
                    if (next.RetrySameRequest) turn--;
                    continueStage = next.ContinueStage;
                    continue;
                }

                guards.EmptyStops = 0;

                foreach (var call in calls)
                {
                    if (string.IsNullOrEmpty(call.Id))
                        call.Id = Guid.NewGuid().ToString("N")[..8];
                }

                foreach (var call in calls)
                {
                    ct.ThrowIfCancellationRequested();

                    var label = $"{call.Function.Name}({Transcript.Preview(call.Function.Arguments, 70)})";
                    var step = run.AddStep(label, "running");
                    gate.SetStage($"Executando {call.Function.Name}…");
                    logs.Write("agente", $"TOOL {call.Function.Name} {Transcript.Preview(call.Function.Arguments, 240)}");

                    string result;
                    var failed = false;
                    try
                    {
                        result = call.Function.Name.StartsWith("browser_", StringComparison.Ordinal)
                            ? await browser.ExecuteAsync(call.Function.Name, call.Function.Arguments, ct)
                            : await tools.ExecuteAsync(call.Function.Name, call.Function.Arguments, ct);
                        failed = result.StartsWith("ERRO:", StringComparison.Ordinal);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        result = "ERRO: " + ex.Message;
                        failed = true;
                    }

                    run.UpdateStep(step, failed ? "blocked" : "completed");
                    if (call.Function.Name.StartsWith("browser_", StringComparison.Ordinal))
                        guards.ConsecutiveBrowserFailures = failed ? guards.ConsecutiveBrowserFailures + 1 : 0;
                    if (!failed && Transcript.IsFileChange(call.Function.Name, call.Function.Arguments))
                    {
                        guards.WroteFiles = true;
                        guards.StopsWithoutWrite = 0;
                    }
                    logs.Write("agente", (failed ? "ERRO " : "OK   ") + Transcript.Preview(result, 240));
                    messages.Add(new ChatMessage { Role = "tool", ToolCallId = call.Id, Content = result });

                    if (guards.ConsecutiveBrowserFailures >= 5)
                    {
                        run.Pause("O navegador falhou cinco vezes seguidas. A execução foi pausada para evitar repetição infinita; o progresso foi salvo.");
                        logs.Write("agente", $"Run {run.Id[..8]} pausada após cinco falhas consecutivas do navegador.");
                        run.SaveTranscript(messages);
                        return;
                    }
                }

                run.SaveTranscript(messages);
            }
        }
        catch (OperationCanceledException)
        {
            run.Pause("Execução pausada pelo usuário. O progresso foi salvo. Use Retomar objetivo para continuar deste ponto.");
            logs.Write("agente", $"Run {run.Id[..8]} pausada.");
        }
        catch (Exception ex)
        {
            var reason = ex.Message.Length <= 400 ? ex.Message : ex.Message[..400] + "…";
            run.Pause(reason + " O progresso foi salvo. Use Retomar objetivo para continuar deste ponto.");
            logs.Write("agente", $"Run {run.Id[..8]} interrompida: {ex.Message}");
        }
        finally
        {
            Transcript.CloseOpenToolCalls(messages);
            run.SaveTranscript(messages);
            conversation.Touch();
            gate.EndIfCurrent(run.Id);
            cts.Dispose();
        }
    }
}
