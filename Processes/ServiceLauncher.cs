using System.Diagnostics;
using BonsaiAgent.Stores;

namespace BonsaiAgent.Processes;

internal static class ServiceLauncher
{
    public static ProcessStartInfo Create(string service, ServiceSettings config) =>
        service == "llama" ? Llama(config) : CamoFox(config);

    private static ProcessStartInfo Llama(ServiceSettings config)
    {
        if (!File.Exists(config.LlamaLauncherPath))
            throw new FileNotFoundException("Script do llama-server não encontrado.", config.LlamaLauncherPath);

        var info = Redirected("powershell.exe");
        info.WorkingDirectory = Path.GetDirectoryName(config.LlamaLauncherPath)!;
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-ExecutionPolicy");
        info.ArgumentList.Add("Bypass");
        info.ArgumentList.Add("-File");
        info.ArgumentList.Add(config.LlamaLauncherPath);
        foreach (var argument in config.LlamaArguments) info.ArgumentList.Add(argument);
        return info;
    }

    private static ProcessStartInfo CamoFox(ServiceSettings config)
    {
        if (!Directory.Exists(config.CamoFoxProjectDirectory))
            throw new DirectoryNotFoundException(
                $"Diretório do CamoFox não encontrado: {config.CamoFoxProjectDirectory}");
        if (!File.Exists(Path.Combine(config.CamoFoxProjectDirectory, "package.json")))
            throw new FileNotFoundException("package.json do CamoFox não encontrado.");

        var info = Redirected("node.exe");
        info.WorkingDirectory = config.CamoFoxProjectDirectory;
        info.ArgumentList.Add(Path.Combine(config.CamoFoxProjectDirectory, "server.js"));
        info.Environment["CAMOFOX_CRASH_REPORT_ENABLED"] = "false";
        return info;
    }

    private static ProcessStartInfo Redirected(string fileName) => new()
    {
        FileName = fileName,
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
}
