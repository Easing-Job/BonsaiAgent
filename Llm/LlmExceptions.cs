namespace BonsaiAgent.Llm;

// O llama-server responde 500 e descarta a rodada inteira quando o modelo corta o JSON
// dos argumentos (aspas sem fechar, comum em caminho Windows). Dá para recuperar no loop.
public sealed class MalformedToolCallException(string serverMessage, string? fragment) : InvalidOperationException(serverMessage)
{
    public string? Fragment { get; } = fragment;
}

public sealed class ContextSizeException(string serverMessage, int promptTokens, int contextTokens) : InvalidOperationException(serverMessage)
{
    public int PromptTokens { get; } = promptTokens;
    public int ContextTokens { get; } = contextTokens;
}
