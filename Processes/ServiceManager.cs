using System.Collections.Concurrent;
using System.Diagnostics;
using BonsaiAgent.Logging;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Processes;

public sealed class ServiceManager(
    ServiceSettingsStore settings,
    IHttpClientFactory clients,
    LogHub logs) : IAsyncDisposable
{
    private readonly ServiceHealthProbe _probe = new(clients);
    private readonly ConcurrentDictionary<string, Process> _managed = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _operations = new(1, 1);

    public async Task<object> GetOverviewAsync(CancellationToken ct) => new
    {
        config = settings.PublicDto(),
        services = new
        {
            llama = await GetStatusAsync("llama", ct),
            camofox = await GetStatusAsync("camofox", ct)
        }
    };

    public async Task<ManagedServiceStatus> GetStatusAsync(string service, CancellationToken ct)
    {
        service = Normalize(service);
        var config = settings.Get();
        var url = service == "llama" ? config.LlamaUrl : config.CamoFoxUrl;
        var process = LiveManaged(service);
        var probe = await _probe.CheckAsync(service, url, ct);
        return new ManagedServiceStatus(
            service,
            probe.Online,
            process is not null,
            process is not null && !probe.Online,
            process?.Id,
            url,
            probe.Detail);
    }

    public Task<ManagedServiceStatus> TestAsync(string service, CancellationToken ct) =>
        GetStatusAsync(service, ct);

    public async Task<ManagedServiceStatus> StartAsync(string service, CancellationToken ct)
    {
        service = Normalize(service);
        await _operations.WaitAsync(ct);
        try
        {
            var current = await GetStatusAsync(service, ct);
            if (current.Online || current.Starting) return current;

            Launch(service, ServiceLauncher.Create(service, settings.Get()), restart: false);
            return await GetStatusAsync(service, ct);
        }
        finally
        {
            _operations.Release();
        }
    }

    public async Task<ManagedServiceStatus> StopAsync(string service, CancellationToken ct)
    {
        service = Normalize(service);
        await _operations.WaitAsync(ct);
        try
        {
            var process = LiveManaged(service);
            if (process is null)
            {
                var status = await GetStatusAsync(service, ct);
                if (status.Online)
                    throw new InvalidOperationException(
                        $"{service} está rodando externamente. Por segurança, somente processos iniciados pelo Agent podem ser encerrados.");
                return status;
            }

            await StopProcessAsync(service, process, ct);
            return await GetStatusAsync(service, ct);
        }
        finally
        {
            _operations.Release();
        }
    }

    public async Task<ManagedServiceStatus> RestartAsync(string service, CancellationToken ct)
    {
        service = Normalize(service);
        await _operations.WaitAsync(ct);
        try
        {
            var process = LiveManaged(service);
            if (process is null)
            {
                var status = await GetStatusAsync(service, ct);
                if (status.Online)
                    throw new InvalidOperationException(
                        $"{service} está rodando externamente. Pare-o manualmente antes de iniciá-lo pelo Agent.");
            }
            else
            {
                await StopProcessAsync(service, process, ct);
            }

            Launch(service, ServiceLauncher.Create(service, settings.Get()), restart: true);
            return await GetStatusAsync(service, ct);
        }
        finally
        {
            _operations.Release();
        }
    }

    private void Launch(string service, ProcessStartInfo startInfo, bool restart)
    {
        var source = service == "llama" ? "bonsai" : "camofox";
        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) logs.Write(source, e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) logs.Write(source, e.Data); };
        process.Exited += (_, _) => OnExited(service, process, source);

        if (!process.Start())
            throw new InvalidOperationException(restart
                ? $"Não foi possível reiniciar {service}."
                : $"Não foi possível iniciar {service}.");

        _managed[service] = process;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        logs.Write(source, restart
            ? $"Processo reiniciado pelo Agent (PID {process.Id})."
            : $"Processo iniciado pelo Agent (PID {process.Id}).");
    }

    private Process? LiveManaged(string service)
    {
        if (!_managed.TryGetValue(service, out var process)) return null;
        try
        {
            if (!process.HasExited) return process;
        }
        catch { }
        _managed.TryRemove(service, out _);
        process.Dispose();
        return null;
    }

    private async Task StopProcessAsync(string service, Process process, CancellationToken ct)
    {
        var source = service == "llama" ? "bonsai" : "camofox";
        try
        {
            if (!process.HasExited)
            {
                logs.Write(source, $"Encerrando processo gerenciado PID {process.Id}…");
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(ct);
            }
        }
        finally
        {
            _managed.TryRemove(new KeyValuePair<string, Process>(service, process));
            process.Dispose();
        }
    }

    private void OnExited(string service, Process process, string source)
    {
        try { logs.Write(source, $"Processo encerrado com código {process.ExitCode}."); } catch { }
        _managed.TryRemove(new KeyValuePair<string, Process>(service, process));
    }

    private static string Normalize(string service)
    {
        var value = service.Trim().ToLowerInvariant();
        return value is "llama" or "camofox"
            ? value
            : throw new ArgumentException("Serviço deve ser 'llama' ou 'camofox'.");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var pair in _managed.ToArray())
        {
            try { await StopProcessAsync(pair.Key, pair.Value, CancellationToken.None); } catch { }
        }
        _operations.Dispose();
    }
}
