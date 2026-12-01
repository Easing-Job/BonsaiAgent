using System.Text.Json;

namespace BonsaiAgent.Tools;

internal static class ToolSchema
{
    public static object Function(string name, string description, object properties, params string[] required) => new
    {
        type = "function",
        function = new { name, description, parameters = new { type = "object", properties, required } }
    };

    public static object String(string description) => new { type = "string", description };
    public static object Integer(string description) => new { type = "integer", description };
    public static object Boolean(string description) => new { type = "boolean", description };

    public static string RequiredString(JsonElement args, string prop) =>
        args.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new ArgumentException($"argumento '{prop}' ausente");

    public static string? OptionalString(JsonElement args, string prop) =>
        args.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static int OptionalInt(JsonElement args, string prop, int fallback) =>
        args.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : fallback;

    public static bool OptionalBool(JsonElement args, string prop) =>
        args.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.True;

    public static string? JsonString(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static int JsonInt(JsonElement root, string property, int fallback) =>
        root.TryGetProperty(property, out var value) && value.TryGetInt32(out var number)
            ? number
            : fallback;

    public static bool JsonBool(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    public static string FirstLine(string text, int max = 200)
    {
        var line = text.Split('\n', 2)[0].Trim();
        return line.Length <= max ? line : line[..max] + "…";
    }
}
