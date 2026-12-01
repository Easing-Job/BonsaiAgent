namespace BonsaiAgent.Stores;

public sealed class ServiceSettings
{
    public string LlamaUrl { get; set; } = "http://127.0.0.1:8080";
    public string ModelName { get; set; } = "bonsai";
    public string LlamaLauncherPath { get; set; } = @"C:\GitHub\bonsai-agent\scripts\start-bonsai-32k.ps1";
    public string[] LlamaArguments { get; set; } = [];
    public string CamoFoxUrl { get; set; } = "http://127.0.0.1:9377";
    public string CamoFoxProjectDirectory { get; set; } = @"C:\GitHub\camofox-browser";
    public string CamoFoxUserId { get; set; } = "bonsai-agent";
    public string CamoFoxSessionKey { get; set; } = "bonsai-main";
    public string? CamoFoxAccessKey { get; set; }

    public ServiceSettings Copy() => new()
    {
        LlamaUrl = LlamaUrl,
        ModelName = ModelName,
        LlamaLauncherPath = LlamaLauncherPath,
        LlamaArguments = [.. LlamaArguments],
        CamoFoxUrl = CamoFoxUrl,
        CamoFoxProjectDirectory = CamoFoxProjectDirectory,
        CamoFoxUserId = CamoFoxUserId,
        CamoFoxSessionKey = CamoFoxSessionKey,
        CamoFoxAccessKey = CamoFoxAccessKey
    };
}

public sealed record ServiceSettingsUpdate(
    string LlamaUrl,
    string ModelName,
    string LlamaLauncherPath,
    string[]? LlamaArguments,
    string CamoFoxUrl,
    string CamoFoxProjectDirectory,
    string CamoFoxUserId,
    string CamoFoxSessionKey,
    string? CamoFoxAccessKey,
    bool ClearCamoFoxAccessKey = false);
