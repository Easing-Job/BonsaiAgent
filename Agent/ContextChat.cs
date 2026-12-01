using System.Text.Json;
using BonsaiAgent.Domain;
using BonsaiAgent.Gpu;
using BonsaiAgent.Llm;
using BonsaiAgent.Logging;

namespace BonsaiAgent.Agent;

internal sealed class ContextChat
{
    private readonly LlmClient _llm;
    private readonly GpuThermalGuard _gpu;
    private readonly LogHub _logs;
    private readonly Func<IReadOnlyList<object>> _tools;
    private int _contextTokens;
    private double _promptScale = 1;
    private int _toolSchemaTokens = -1;

    public ContextChat(
        LlmClient llm,
        GpuThermalGuard gpu,
        LogHub logs,
        Func<IReadOnlyList<object>> tools,
        int contextTokens)
    {
        _llm = llm;
        _gpu = gpu;
        _logs = logs;
        _tools = tools;
        _contextTokens = contextTokens > 0 ? contextTokens : PromptWindow.DefaultContextTokens;
    }

    private int ToolSchemaTokens
    {
        get
        {
            if (_toolSchemaTokens >= 0) return _toolSchemaTokens;
            _toolSchemaTokens = PromptWindow.EstimateTokens(JsonSerializer.Serialize(_tools()));
            return _toolSchemaTokens;
        }
    }

    public async Task<ChatMessage> SendAsync(List<ChatMessage> messages, Action<string> setStage, CancellationToken ct)
    {
        var attempts = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var messageBudget = Math.Max(400, (int)(PromptWindow.FitBudget(_contextTokens) / _promptScale) - ToolSchemaTokens);
            var fit = PromptWindow.Fit(messages, messageBudget);
            if (fit.DroppedRounds > 0 || attempts > 0)
                _logs.Write("agente", $"Contexto: ~{fit.EstimatedTokens} tokens estimados, teto {messageBudget}, escala {_promptScale:0.00}, trocas omitidas {fit.DroppedRounds}.");

            var cutByHeat = false;
            using (var watch = _gpu.BeginWatch(setStage, ct))
            {
                try
                {
                    return await _llm.ChatAsync(fit.Messages, _tools(), watch.Token, PromptWindow.CompletionTokens);
                }
                catch (OperationCanceledException) when (watch.Tripped && !ct.IsCancellationRequested)
                {
                    cutByHeat = true;
                }
                catch (ContextSizeException ex)
                {
                    attempts++;
                    var context = ex.ContextTokens > 0 ? ex.ContextTokens : _contextTokens;
                    if (ex.ContextTokens > 0) _contextTokens = ex.ContextTokens;

                    var estimated = Math.Max(1, fit.EstimatedTokens + ToolSchemaTokens);
                    var measured = Math.Max(1, ex.PromptTokens);
                    _promptScale = Math.Max(_promptScale, measured / (double)estimated * 1.35);

                    if (!messages.Any(m => m.Content?.Contains("[excesso de tokens]", StringComparison.Ordinal) == true))
                        messages.Add(new ChatMessage { Role = "user", Content = KnownProblems.ContextOverflow(measured, context) });

                    _logs.Write("agente", $"Problema conhecido: excesso de tokens ({measured} > {context}). Reenviando em partes menores.");
                    if (attempts >= 4)
                        throw new InvalidOperationException(
                            $"O pedido tinha {measured} tokens e a janela é {context}. O recorte em partes menores também não coube.");
                }
            }

            if (cutByHeat)
            {
                _logs.Write("agente", "Geração cortada porque a GPU passou do limite. O mesmo pedido volta quando ela esfriar.");
                await _gpu.WaitUntilCoolAsync(setStage, ct);
            }
        }
    }
}
