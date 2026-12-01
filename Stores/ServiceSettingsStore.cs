using System.Text.Json;
using BonsaiAgent.Configuration;
using Microsoft.Extensions.Options;

namespace BonsaiAgent.Stores;

public sealed class ServiceSettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly object _lock = new();
    private readonly string _filePath;
    private ServiceSettings _settings;

    public event Action? Changed;

    public ServiceSettingsStore(IOptions<AgentOptions> options)
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BonsaiAgent");
        Directory.CreateDirectory(root);
        _filePath = Path.Combine(root, "service-settings.json");
        _settings = Load() ?? Defaults(options.Value);
    }

    public ServiceSettings Get()
    {
        lock (_lock) return _settings.Copy();
    }

    public object PublicDto()
    {
        var value = Get();
        return new
        {
            llamaUrl = value.LlamaUrl,
            modelName = value.ModelName,
            llamaLauncherPath = value.LlamaLauncherPath,
            llamaArguments = value.LlamaArguments,
            camoFoxUrl = value.CamoFoxUrl,
            camoFoxProjectDirectory = value.CamoFoxProjectDirectory,
            camoFoxUserId = value.CamoFoxUserId,
            camoFoxSessionKey = value.CamoFoxSessionKey,
            hasCamoFoxAccessKey = !string.IsNullOrWhiteSpace(value.CamoFoxAccessKey)
        };
    }

    public object Update(ServiceSettingsUpdate request)
    {
        var next = new ServiceSettings
        {
            LlamaUrl = ServiceSettingsRules.ValidUrl(request.LlamaUrl, "URL do llama-server"),
            ModelName = ServiceSettingsRules.Required(request.ModelName, "modelo"),
            LlamaLauncherPath = ServiceSettingsRules.FullPath(request.LlamaLauncherPath, "script do llama-server"),
            LlamaArguments = ServiceSettingsRules.ValidateArguments(request.LlamaArguments),
            CamoFoxUrl = ServiceSettingsRules.ValidUrl(request.CamoFoxUrl, "URL do CamoFox"),
            CamoFoxProjectDirectory = ServiceSettingsRules.FullPath(request.CamoFoxProjectDirectory, "diretório do CamoFox"),
            CamoFoxUserId = ServiceSettingsRules.Required(request.CamoFoxUserId, "UserId do CamoFox"),
            CamoFoxSessionKey = ServiceSettingsRules.Required(request.CamoFoxSessionKey, "SessionKey do CamoFox")
        };

        lock (_lock)
        {
            next.CamoFoxAccessKey = request.ClearCamoFoxAccessKey
                ? null
                : string.IsNullOrEmpty(request.CamoFoxAccessKey)
                    ? _settings.CamoFoxAccessKey
                    : request.CamoFoxAccessKey.Trim();
            Save(next);
            _settings = next;
        }

        Changed?.Invoke();
        return PublicDto();
    }

    private ServiceSettings? Load()
    {
        try
        {
            return File.Exists(_filePath)
                ? JsonSerializer.Deserialize<ServiceSettings>(File.ReadAllText(_filePath))
                : null;
        }
        catch
        {
            return null;
        }
    }

    private void Save(ServiceSettings value)
    {
        var temp = _filePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Json));
        File.Move(temp, _filePath, true);
    }

    private static ServiceSettings Defaults(AgentOptions value) => new()
    {
        LlamaUrl = value.LlmUrl,
        ModelName = value.ModelName,
        LlamaLauncherPath = value.LlamaLauncherPath,
        LlamaArguments = [.. value.LlamaLauncherArguments],
        CamoFoxUrl = value.CamoFoxUrl,
        CamoFoxProjectDirectory = value.CamoFoxProjectDirectory,
        CamoFoxUserId = value.CamoFoxUserId,
        CamoFoxSessionKey = value.CamoFoxSessionKey,
        CamoFoxAccessKey = value.CamoFoxAccessKey
    };
}
