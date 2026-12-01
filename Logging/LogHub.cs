using System.Collections.Concurrent;
using System.Threading.Channels;

namespace BonsaiAgent.Logging;

// Buffer simples em memória + streaming NDJSON para a aba Terminal (Bonsai / Agente).
public class LogHub
{
    private sealed class StreamBucket
    {
        public readonly object Lock = new();
        public readonly Queue<string> Lines = new();
        public readonly List<Channel<string>> Subscribers = [];
    }

    private readonly ConcurrentDictionary<string, StreamBucket> _buckets = new(StringComparer.OrdinalIgnoreCase);

    public void Write(string source, string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        var bucket = _buckets.GetOrAdd(source, _ => new StreamBucket());
        Channel<string>[] subs;
        lock (bucket.Lock)
        {
            bucket.Lines.Enqueue(line);
            while (bucket.Lines.Count > 200) bucket.Lines.Dequeue();
            subs = [.. bucket.Subscribers];
        }
        foreach (var ch in subs) ch.Writer.TryWrite(line);
    }

    public (string[] Snapshot, ChannelReader<string> Reader, IDisposable Subscription) Subscribe(string source)
    {
        var bucket = _buckets.GetOrAdd(source, _ => new StreamBucket());
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(200)
        {
            FullMode = BoundedChannelFullMode.DropOldest
        });

        string[] snapshot;
        lock (bucket.Lock)
        {
            snapshot = [.. bucket.Lines];
            bucket.Subscribers.Add(channel);
        }

        return (snapshot, channel.Reader, new Unsubscriber(bucket, channel));
    }

    private sealed class Unsubscriber(StreamBucket bucket, Channel<string> channel) : IDisposable
    {
        public void Dispose()
        {
            lock (bucket.Lock) bucket.Subscribers.Remove(channel);
            channel.Writer.TryComplete();
        }
    }
}
