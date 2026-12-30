namespace FPVChaseAndTag.Networking.Transport;

public sealed class BoundedInbox<T>
{
    private readonly Queue<Entry> _items;
    private readonly Lock _lock = new();
    private long _rejectedNonCriticalCount;
    private long _rejectedCriticalCount;
    private long _evictedNonCriticalCount;

    public BoundedInbox(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

        Capacity = capacity;
        _items = new Queue<Entry>(capacity);
    }

    public int Capacity { get; }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _items.Count;
            }
        }
    }

    public long RejectedCount =>
        Interlocked.Read(ref _rejectedNonCriticalCount) +
        Interlocked.Read(ref _rejectedCriticalCount);

    public long RejectedNonCriticalCount => Interlocked.Read(ref _rejectedNonCriticalCount);

    public long RejectedCriticalCount => Interlocked.Read(ref _rejectedCriticalCount);

    public long EvictedNonCriticalCount => Interlocked.Read(ref _evictedNonCriticalCount);

    public bool TryEnqueue(T item) => TryEnqueue(item, critical: false);

    /// <summary>
    /// Adds an item without ever silently displacing another critical item.
    /// When the inbox is full, a critical item may replace the oldest queued
    /// non-critical item. A full inbox containing only critical items rejects
    /// the new critical item so the owner can fail the connection explicitly.
    /// </summary>
    public bool TryEnqueue(T item, bool critical)
    {
        lock (_lock)
        {
            if (_items.Count >= Capacity)
            {
                if (!critical)
                {
                    Interlocked.Increment(ref _rejectedNonCriticalCount);
                    return false;
                }

                var evicted = false;
                var count = _items.Count;
                for (var index = 0; index < count; index++)
                {
                    var queued = _items.Dequeue();
                    if (!evicted && !queued.Critical)
                    {
                        evicted = true;
                        continue;
                    }

                    _items.Enqueue(queued);
                }

                if (!evicted)
                {
                    Interlocked.Increment(ref _rejectedCriticalCount);
                    return false;
                }

                Interlocked.Increment(ref _evictedNonCriticalCount);
            }

            _items.Enqueue(new Entry(item, critical));
            return true;
        }
    }

    public bool TryDequeue(out T? item)
    {
        lock (_lock)
        {
            if (!_items.TryDequeue(out var first))
            {
                item = default;
                return false;
            }

            item = first.Item;
            return true;
        }
    }

    private readonly record struct Entry(T Item, bool Critical);
}
