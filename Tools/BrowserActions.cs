using System.Text.Json;
using System.Text.RegularExpressions;

namespace BonsaiAgent.Tools;

internal sealed class BrowserActions(BrowserClient client)
{
    private const int DefaultChars = 4000;
    private const int MaxChars = 6_000;
    private static readonly Regex RefPattern = new(@"^e\d{1,5}$", RegexOptions.Compiled);

    public async Task<string> OpenAsync(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return "ERRO: URL inválida (use http ou https).";

        if (client.TabId is null)
        {
            var created = await client.SendAsync(HttpMethod.Post, "tabs", new
            {
                userId = client.Config.CamoFoxUserId,
                sessionKey = client.Config.CamoFoxSessionKey,
                url = uri.ToString()
            }, ct);
            if (!created.Ok) return client.Error(created);

            using var json = JsonDocument.Parse(created.Body);
            client.TabId = ToolSchema.JsonString(json.RootElement, "tabId");
            if (string.IsNullOrWhiteSpace(client.TabId))
                return "ERRO: CamoFox criou a aba sem retornar tabId.";
            client.Logs.Write("agente", $"Aba CamoFox criada: {client.TabId}.");
        }
        else
        {
            var navigated = await client.SendAsync(HttpMethod.Post, client.TabPath("navigate"), new
            {
                userId = client.Config.CamoFoxUserId,
                url = uri.ToString(),
                sessionKey = client.Config.CamoFoxSessionKey
            }, ct);
            if (BrowserClient.IsExpired(navigated.Status))
            {
                client.TabId = null;
                return await OpenAsync(url, ct);
            }
            if (!navigated.Ok) return client.Error(navigated);
        }

        return await SnapshotAsync(0, DefaultChars, ct);
    }

    public async Task<string> SnapshotAsync(int startChar, int maxChars, CancellationToken ct)
    {
        var ensure = await client.EnsureTabAsync(ct);
        if (ensure is not null) return ensure;

        startChar = Math.Max(0, startChar);
        maxChars = Math.Clamp(maxChars, 500, MaxChars);
        var path = $"{client.TabPath("snapshot")}?userId={BrowserClient.Escape(client.Config.CamoFoxUserId)}&format=text&offset={startChar}";
        var response = await client.SendAsync(HttpMethod.Get, path, null, ct);
        if (!response.Ok) return client.Error(response);

        using var json = JsonDocument.Parse(response.Body);
        var root = json.RootElement;
        var snapshot = ToolSchema.JsonString(root, "snapshot") ?? "";
        var chunk = snapshot[..Math.Min(snapshot.Length, maxChars)];
        var total = ToolSchema.JsonInt(root, "totalChars", startChar + snapshot.Length);
        var next = startChar + chunk.Length;
        var hasMore = next < total || ToolSchema.JsonBool(root, "hasMore") && chunk.Length == snapshot.Length;

        return $"pagina: {ToolSchema.JsonString(root, "url") ?? "(URL não informada)"}\n" +
               $"texto: {startChar}-{next} de {total} chars | has_more={hasMore}" +
               (hasMore ? $" | next_start_char={next}" : "") + "\n" +
               $"refs: {ToolSchema.JsonInt(root, "refsCount", 0)}\n--- snapshot CamoFox ---\n{chunk}";
    }

    public async Task<string> AxAsync(int startChar, int maxChars, CancellationToken ct)
    {
        var ensure = await client.EnsureTabAsync(ct);
        if (ensure is not null) return ensure;

        startChar = Math.Max(0, startChar);
        maxChars = Math.Clamp(maxChars, 500, MaxChars);
        var response = await client.SendAsync(HttpMethod.Get,
            $"{client.TabPath("ax")}?userId={BrowserClient.Escape(client.Config.CamoFoxUserId)}", null, ct);
        if (!response.Ok) return client.Error(response);

        using var json = JsonDocument.Parse(response.Body);
        var root = json.RootElement;
        var snapshot = ToolSchema.JsonString(root, "snapshot") ?? "";
        startChar = Math.Min(startChar, snapshot.Length);
        var chunk = snapshot.Substring(startChar, Math.Min(maxChars, snapshot.Length - startChar));
        var next = startChar + chunk.Length;
        var hasMore = next < snapshot.Length;

        return $"pagina: {ToolSchema.JsonString(root, "title") ?? "(sem título)"} | url: {ToolSchema.JsonString(root, "url") ?? "(URL não informada)"}\n" +
               $"acessibilidade: {startChar}-{next} de {snapshot.Length} chars | has_more={hasMore}" +
               (hasMore ? $" | next_start_char={next}" : "") +
               $"\n--- acessibilidade completa (somente leitura) ---\n{chunk}";
    }

    public async Task<string> ActionablesAsync(int limit, CancellationToken ct)
    {
        var ensure = await client.EnsureTabAsync(ct);
        if (ensure is not null) return ensure;

        limit = Math.Clamp(limit, 1, 200);
        var response = await client.SendAsync(HttpMethod.Get,
            $"{client.TabPath("actionables")}?userId={BrowserClient.Escape(client.Config.CamoFoxUserId)}&limit={limit}", null, ct);
        if (!response.Ok) return client.Error(response);

        var body = response.Body.Length <= MaxChars
            ? response.Body
            : response.Body[..MaxChars] + "\n… resposta truncada; reduza limit para obter menos candidatos.";
        return "--- elementos acionáveis CamoFox ---\n" + body;
    }

    public async Task<string> ClickAsync(string refId, CancellationToken ct)
    {
        if (!RefPattern.IsMatch(refId)) return $"ERRO: referência inválida: {refId}";
        var ensure = await client.EnsureTabAsync(ct);
        if (ensure is not null) return ensure;
        var response = await client.SendAsync(HttpMethod.Post, client.TabPath("click"),
            new { userId = client.Config.CamoFoxUserId, @ref = refId }, ct);
        return response.Ok
            ? $"clicado {refId}. As referências podem ter mudado; rode browser_snapshot."
            : client.Error(response);
    }

    public async Task<string> FillAsync(string refId, string text, bool submit, CancellationToken ct)
    {
        if (!RefPattern.IsMatch(refId)) return $"ERRO: referência inválida: {refId}";
        var ensure = await client.EnsureTabAsync(ct);
        if (ensure is not null) return ensure;
        var response = await client.SendAsync(HttpMethod.Post, client.TabPath("type"), new
        {
            userId = client.Config.CamoFoxUserId,
            @ref = refId,
            text,
            clear = true,
            submit
        }, ct);
        return response.Ok
            ? $"preenchido {refId}{(submit ? " e Enter enviado" : "")}."
            : client.Error(response);
    }

    public async Task<string> PressAsync(string key, CancellationToken ct)
    {
        var ensure = await client.EnsureTabAsync(ct);
        if (ensure is not null) return ensure;
        var response = await client.SendAsync(HttpMethod.Post, client.TabPath("press"),
            new { userId = client.Config.CamoFoxUserId, key }, ct);
        return response.Ok ? $"tecla '{key}' pressionada." : client.Error(response);
    }

    public async Task<string> ScrollAsync(int pixels, CancellationToken ct)
    {
        var ensure = await client.EnsureTabAsync(ct);
        if (ensure is not null) return ensure;
        var amount = (int)Math.Min(Math.Abs((long)pixels), 100_000);
        var response = await client.SendAsync(HttpMethod.Post, client.TabPath("scroll"), new
        {
            userId = client.Config.CamoFoxUserId,
            direction = pixels < 0 ? "up" : "down",
            amount
        }, ct);
        return response.Ok
            ? $"rolado {pixels}px. Rode browser_snapshot para ver o conteúdo atual."
            : client.Error(response);
    }

    public async Task<string> BackAsync(CancellationToken ct)
    {
        var ensure = await client.EnsureTabAsync(ct);
        if (ensure is not null) return ensure;
        var response = await client.SendAsync(HttpMethod.Post, client.TabPath("back"),
            new { userId = client.Config.CamoFoxUserId }, ct);
        return response.Ok ? "navegou para a página anterior. Rode browser_snapshot." : client.Error(response);
    }
}
