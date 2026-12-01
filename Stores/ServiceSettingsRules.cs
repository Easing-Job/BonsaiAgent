namespace BonsaiAgent.Stores;

internal static class ServiceSettingsRules
{
    public static string ValidUrl(string raw, string label)
    {
        var value = Required(raw, label);
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https"))
            throw new ArgumentException($"{label} deve ser uma URL HTTP(S) absoluta.");
        return uri.ToString().TrimEnd('/');
    }

    public static string FullPath(string raw, string label) =>
        Path.GetFullPath(Required(raw, label));

    public static string Required(string? raw, string label)
    {
        var value = raw?.Trim();
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"Informe {label}.");
        return value;
    }

    public static string[] ValidateArguments(string[]? values)
    {
        values ??= [];
        if (values.Length > 40) throw new ArgumentException("Use no máximo 40 argumentos.");
        return values.Select(value =>
        {
            var clean = value?.Trim() ?? "";
            if (clean.Length > 300 || clean.IndexOfAny(['\r', '\n', '\0']) >= 0)
                throw new ArgumentException("Um argumento do launcher é inválido.");
            return clean;
        }).Where(value => value.Length > 0).ToArray();
    }
}
