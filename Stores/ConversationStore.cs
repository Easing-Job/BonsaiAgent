using System.Collections.Concurrent;
using BonsaiAgent.Domain;

namespace BonsaiAgent.Stores;

public class ConversationStore
{
    private readonly ConcurrentDictionary<string, Conversation> _conversations = new();
    private readonly ConcurrentDictionary<string, AgentRun> _runs = new();

    public Conversation Create(string objective, out AgentRun firstRun)
    {
        var conv = new Conversation(objective);
        firstRun = conv.AddRun(objective);
        _conversations[conv.Id] = conv;
        _runs[firstRun.Id] = firstRun;
        return conv;
    }

    public AgentRun? AddMessage(string conversationId, string objective)
    {
        if (!_conversations.TryGetValue(conversationId, out var conv)) return null;
        var run = conv.AddRun(objective);
        _runs[run.Id] = run;
        return run;
    }

    public Conversation? GetConversation(string id) => _conversations.GetValueOrDefault(id);
    public AgentRun? GetRun(string id) => _runs.GetValueOrDefault(id);

    public IReadOnlyList<Conversation> List() =>
        _conversations.Values.OrderByDescending(c => c.UpdatedAt).ToList();
}
