using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;

namespace BonsaiAgent.Tools;

internal sealed class WorkspaceCommands(AllowedPath paths, IHttpClientFactory factory)
{
    public async Task<string> FetchUrl(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new ArgumentException("URL inválida (use http ou https)");

        var http = factory.CreateClient("web");
        var html = await http.GetStringAsync(uri, ct);

        var text = Regex.Replace(html, @"<(script|style)\b[^>]*>.*?</\1>", " ",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = Regex.Replace(text, "<[^>]+>", " ");
        text = WebUtility.HtmlDecode(Regex.Replace(text, @"\s+", " ")).Trim();
        return text.Length <= WorkspaceLimits.MaxPageChars ? text : text[..WorkspaceLimits.MaxPageChars] + $"\n...[cortado: {text.Length} caracteres]";
    }

    public async Task<string> RunCommand(string command, string? workingDir, CancellationToken ct)
    {
        var dir = string.IsNullOrWhiteSpace(workingDir) ? paths.Resolve(".") : paths.Resolve(workingDir);
        if (!Directory.Exists(dir)) return $"ERRO: diretório não existe: {dir}";

        var psi = new ProcessStartInfo("powershell.exe")
        {
            WorkingDirectory = dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add(command);

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            return ct.IsCancellationRequested ? "ERRO: comando cancelado" : "ERRO: tempo limite de 3 minutos";
        }

        var output = await stdout + await stderr;
        if (output.Length > 6000) output = output[..6000] + $"\n...[cortado: {output.Length} caracteres]";
        return $"dir={dir} | exit={process.ExitCode}\n{output}";
    }
}
