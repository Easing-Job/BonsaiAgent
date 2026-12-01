namespace BonsaiAgent.Configuration;

public class AgentOptions
{
    public const int DefaultContextTokens = 16384;

    public string LlmUrl { get; set; } = "http://127.0.0.1:8080";
    public string ModelName { get; set; } = "bonsai";
    public int ContextTokens { get; set; } = DefaultContextTokens;
    public int GpuTempLimitC { get; set; } = 80;
    public int GpuTempResumeC { get; set; } = 72;
    public int GpuPollSeconds { get; set; } = 5;
    public string LlamaLauncherPath { get; set; } = @"C:\GitHub\bonsai-agent\scripts\start-bonsai-32k.ps1";
    public string[] LlamaLauncherArguments { get; set; } = [];
    public string CamoFoxUrl { get; set; } = "http://127.0.0.1:9377";
    public string CamoFoxProjectDirectory { get; set; } = @"C:\GitHub\camofox-browser";
    public string CamoFoxUserId { get; set; } = "bonsai-agent";
    public string CamoFoxSessionKey { get; set; } = "bonsai-main";
    public string? CamoFoxAccessKey { get; set; }
}
