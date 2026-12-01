using System.Diagnostics;
using System.Globalization;
using BonsaiAgent.Configuration;
using BonsaiAgent.Logging;
using Microsoft.Extensions.Options;

namespace BonsaiAgent.Gpu;

// A geração do llama-server deixa a placa a 100% por vários minutos. Medir só
// antes do pedido deixa a temperatura subir de 72 °C até 90 °C no meio da chamada.
// Este guarda espera a placa esfriar antes de começar e corta a chamada em andamento
// quando ela passa do limite.
public sealed class GpuThermalGuard(IOptions<AgentOptions> opts, LogHub logs)
{
    private readonly AgentOptions _o = opts.Value;
    private bool _unavailableLogged;

    public async Task WaitUntilCoolAsync(Action<string> setStage, CancellationToken ct)
    {
        if (!TryLimits(out var limit, out var resume)) return;

        var sample = ReadHottest();
        // Qualquer valor acima do retorno já está quente demais para começar outra geração.
        if (sample is null || sample.Celsius <= resume) return;

        logs.Write("agente", $"GPU {sample.Name} a {sample.Celsius} °C. Aguardando {resume} °C antes de chamar o modelo (limite {limit}).");
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            setStage($"GPU {sample.Name} a {sample.Celsius} °C · aguardando esfriar até {resume} °C");
            await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(_o.GpuPollSeconds, 2, 30)), ct);

            sample = ReadHottest();
            if (sample is null || sample.Celsius <= resume)
            {
                if (sample is not null)
                    logs.Write("agente", $"GPU {sample.Name} a {sample.Celsius} °C. Retomando o modelo.");
                return;
            }
        }
    }

    public GpuHeatWatch BeginWatch(Action<string> setStage, CancellationToken userCt)
    {
        var linked = CancellationTokenSource.CreateLinkedTokenSource(userCt);
        if (!TryLimits(out var limit, out _))
            return new GpuHeatWatch(linked);

        var watch = new GpuHeatWatch(linked);
        watch.Loop = Task.Run(async () =>
        {
            try
            {
                while (!linked.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), linked.Token);
                    var sample = ReadHottest();
                    if (sample is null || sample.Celsius < limit) continue;
                    logs.Write("agente", $"GPU {sample.Name} a {sample.Celsius} °C. Cortando a geração em andamento para não passar do limite de {limit} °C.");
                    setStage($"GPU {sample.Name} a {sample.Celsius} °C · geração interrompida, aguardando esfriar");
                    watch.MarkTripped();
                    await linked.CancelAsync();
                    return;
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { }
        }, CancellationToken.None);
        return watch;
    }

    private bool TryLimits(out int limit, out int resume)
    {
        limit = _o.GpuTempLimitC;
        resume = Math.Min(_o.GpuTempResumeC, limit - 1);
        if (resume < 40) resume = Math.Max(40, limit - 8);
        return limit > 0;
    }

    private GpuSample? ReadHottest()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=name,temperature.gpu --format=csv,noheader,nounits")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (process is null) return Unavailable();

            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(5000))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return Unavailable();
            }
            if (process.ExitCode != 0) return Unavailable();

            GpuSample? hottest = null;
            foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var comma = line.LastIndexOf(',');
                if (comma <= 0) continue;
                var name = line[..comma].Trim();
                if (!int.TryParse(line[(comma + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var celsius))
                    continue;
                if (hottest is null || celsius > hottest.Celsius)
                    hottest = new GpuSample(name, celsius);
            }
            return hottest ?? Unavailable();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Unavailable(ex.Message);
        }
    }

    private GpuSample? Unavailable(string? detail = null)
    {
        if (!_unavailableLogged)
        {
            _unavailableLogged = true;
            var extra = string.IsNullOrWhiteSpace(detail) ? "" : $" ({detail})";
            logs.Write("agente", "Não foi possível ler a temperatura da GPU. O limitador térmico ficou desligado." + extra);
        }
        return null;
    }

    private sealed record GpuSample(string Name, int Celsius);
}
