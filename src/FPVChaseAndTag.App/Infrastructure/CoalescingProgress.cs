using System.Threading;

namespace FPVChaseAndTag.App.Infrastructure;

/// <summary>
/// Posts progress to one synchronization context while replacing equivalent
/// pending snapshots with the newest value. This keeps a stalled WPF dispatcher
/// from replaying seconds of obsolete countdown and role presentation.
/// </summary>
internal sealed class CoalescingProgress<T> : IProgress<T>
{
    private const int DefaultMaximumPendingItems = 64;
    private const int DefaultMaximumItemsPerDispatch = 8;
    private readonly Lock _sync = new();
    private readonly LinkedList<T> _pending = [];
    private readonly SynchronizationContext _context;
    private readonly Action<T> _handler;
    private readonly Func<T, T, bool> _canReplace;
    private readonly int _maximumPendingItems;
    private readonly int _maximumItemsPerDispatch;
    private bool _callbackScheduled;

    public CoalescingProgress(
        Action<T> handler,
        Func<T, T, bool> canReplace,
        SynchronizationContext? context = null,
        int maximumPendingItems = DefaultMaximumPendingItems,
        int maximumItemsPerDispatch = DefaultMaximumItemsPerDispatch)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumPendingItems, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumItemsPerDispatch, 1);
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _canReplace = canReplace ?? throw new ArgumentNullException(nameof(canReplace));
        _context = context ?? SynchronizationContext.Current ??
            throw new InvalidOperationException("A UI synchronization context is required.");
        _maximumPendingItems = maximumPendingItems;
        _maximumItemsPerDispatch = Math.Min(maximumItemsPerDispatch, maximumPendingItems);
    }

    public void Report(T value)
    {
        lock (_sync)
        {
            var replaceable = FindReplaceable(value);
            if (replaceable is not null)
            {
                // Equivalent high-frequency updates are often interleaved with
                // another participant's telemetry, state replication and
                // diagnostics. Keep only the newest update for that lane and
                // move it to the tail so the retained notifications still
                // follow producer order.
                _pending.Remove(replaceable);
                replaceable.Value = value;
                _pending.AddLast(replaceable);
            }
            else
            {
                if (_pending.Count >= _maximumPendingItems)
                {
                    // UI backpressure must never escape into the network loop:
                    // doing so closes an otherwise healthy peer connection.
                    // All known replaceable lanes were compacted above, so a
                    // saturated queue keeps the newest bounded view by
                    // discarding its oldest pending notification.
                    _pending.RemoveFirst();
                }
                _pending.AddLast(value);
            }

            if (_callbackScheduled)
            {
                return;
            }
            _callbackScheduled = true;
            _context.Post(static state => ((CoalescingProgress<T>)state!).Drain(), this);
        }
    }

    private LinkedListNode<T>? FindReplaceable(T value)
    {
        for (var node = _pending.Last; node is not null; node = node.Previous)
        {
            if (_canReplace(node.Value, value))
            {
                return node;
            }
        }
        return null;
    }

    private void Drain()
    {
        try
        {
            for (var index = 0; index < _maximumItemsPerDispatch; index++)
            {
                T item;
                lock (_sync)
                {
                    if (_pending.First is not { } first)
                    {
                        return;
                    }
                    item = first.Value;
                    _pending.RemoveFirst();
                }
                _handler(item);
            }
        }
        finally
        {
            lock (_sync)
            {
                if (_pending.Count == 0)
                {
                    _callbackScheduled = false;
                }
                else
                {
                    _context.Post(static state => ((CoalescingProgress<T>)state!).Drain(), this);
                }
            }
        }
    }
}
