using BonsaiAgent.Configuration;
using BonsaiAgent.Domain;
using BonsaiAgent.Gpu;
using BonsaiAgent.Llm;
using BonsaiAgent.Logging;
using BonsaiAgent.Stores;
using BonsaiAgent.Tools;
using Microsoft.Extensions.Options;

namespace BonsaiAgent.Agent;

// Executa o loop do agente mantendo controle de execução ativa (para pausar/retomar) e logs ao vivo.
public class AgentRunner
{
    private readonly AgentLoop _loop;
    private readonly ExecutionGate _gate = new();

    public AgentRunner(
        LlmClient llm,
        WorkspaceTools tools,
        BrowserTools browser,
        ContextDirsStore allowedDirs,
        LogHub logs,
        GpuThermalGuard gpu,
        IOptions<AgentOptions> opts)
    {
        var chat = new ContextChat(
            llm,
            gpu,
            logs,
            () => [.. tools.Definitions, .. browser.Definitions],
            opts.Value.ContextTokens);
        _loop = new AgentLoop(chat, tools, browser, allowedDirs, logs, gpu, _gate);
    }

    public object? GetExecutionDto() => _gate.ToDto();

    public bool IsBusy => _gate.IsBusy;

    public bool TryStart(Conversation conversation, AgentRun run)
    {
        if (!_gate.TryBegin(run.Id, out var cts)) return false;
        _ = Task.Run(() => _loop.RunAsync(conversation, run, cts));
        return true;
    }

    public bool RequestPause(string runId) => _gate.RequestPause(runId);
}
