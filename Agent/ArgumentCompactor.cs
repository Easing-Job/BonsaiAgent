using System.Text.Json;

namespace BonsaiAgent.Agent;

// O llama-server lê de novo o JSON dos argumentos em todo pedido seguinte.
// Cortar a string no meio (um comando longo, um write_file) faz o servidor
// responder 500 na hora, e a retomada repete o mesmo JSON inválido.
internal static class ArgumentCompactor
{
    public static string Compact(string args)
    {
        if (args.Length <= 500) return args;
        try
        {
            using var doc = JsonDocument.Parse(args);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return "{\"omitido\":\"argumentos já enviados\"}";

            var kept = new Dictionary<string, object?>();
            var changed = false;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    var text = prop.Value.GetString() ?? "";
                    if (text.Length > 180)
                    {
                        kept[prop.Name] = text[..120] + $"… [{text.Length} caracteres já enviados]";
                        changed = true;
                    }
                    else
                    {
                        kept[prop.Name] = text;
                    }
                    continue;
                }

                if (prop.Value.ValueKind == JsonValueKind.Number)
                {
                    kept[prop.Name] = prop.Value.TryGetInt64(out var integer) ? integer : prop.Value.GetDouble();
                    continue;
                }

                if (prop.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    kept[prop.Name] = prop.Value.GetBoolean();
                    continue;
                }

                if (prop.Value.ValueKind == JsonValueKind.Null)
                {
                    kept[prop.Name] = null;
                    continue;
                }

                var raw = prop.Value.GetRawText();
                if (raw.Length > 180)
                {
                    kept[prop.Name] = $"[{raw.Length} caracteres já enviados]";
                    changed = true;
                }
                else
                {
                    kept[prop.Name] = JsonSerializer.Deserialize<JsonElement>(raw);
                }
            }

            return changed ? JsonSerializer.Serialize(kept) : args;
        }
        catch (JsonException)
        {
            return "{\"omitido\":\"argumentos já enviados\"}";
        }
    }
}
