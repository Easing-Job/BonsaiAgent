using System.Text.Json.Serialization;
using BonsaiAgent.Domain;

namespace BonsaiAgent.Llm;

public class ChatResponse
{
    [JsonPropertyName("choices")] public List<Choice> Choices { get; set; } = [];
    [JsonPropertyName("usage")] public UsageInfo? Usage { get; set; }
}

public class Choice
{
    [JsonPropertyName("message")] public ChatMessage Message { get; set; } = new();
}

public class UsageInfo
{
    [JsonPropertyName("prompt_tokens")] public int PromptTokens { get; set; }
    [JsonPropertyName("completion_tokens")] public int CompletionTokens { get; set; }
}
