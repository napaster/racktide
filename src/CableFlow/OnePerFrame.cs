namespace RackAutoCableFix;

// Drain only one native insertion per tick; dequeue before invoking it so a failed
// native operation cannot be replayed and charged again on the next tick.
public sealed class OnePerFrame<T>
{
    readonly Queue<T> pending = new();
    public int Count => pending.Count;
    public void Add(T value) => pending.Enqueue(value);
    public void Clear() => pending.Clear();
    public void RunOne(Action<T> action)
    {
        if (pending.TryDequeue(out var value)) action(value);
    }
}
