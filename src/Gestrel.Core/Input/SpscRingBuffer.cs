namespace Gestrel.Core.Input;

/// <summary>
/// Bounded single-producer/single-consumer lock-free queue (NFR-01). The producer is the hook
/// thread, the consumer is the engine thread. Capacity is a power of two; no allocation after
/// construction. When full, <see cref="TryEnqueue"/> fails instead of blocking.
/// </summary>
public sealed class SpscRingBuffer<T>
    where T : struct
{
    private readonly T[] _items;
    private readonly int _mask;
    private long _head; // next slot to read  (consumer-owned)
    private long _tail; // next slot to write (producer-owned)
    private long _dropped;

    public SpscRingBuffer(int capacityPowerOfTwo = 4096)
    {
        if (capacityPowerOfTwo < 2 || (capacityPowerOfTwo & (capacityPowerOfTwo - 1)) != 0)
            throw new ArgumentException("Capacity must be a power of two.", nameof(capacityPowerOfTwo));
        _items = new T[capacityPowerOfTwo];
        _mask = capacityPowerOfTwo - 1;
    }

    public int Capacity => _items.Length;

    public long Dropped => Interlocked.Read(ref _dropped);

    public int Count => (int)(Volatile.Read(ref _tail) - Volatile.Read(ref _head));

    public bool TryEnqueue(in T item)
    {
        var tail = _tail;
        if (tail - Volatile.Read(ref _head) >= _items.Length)
        {
            Interlocked.Increment(ref _dropped);
            return false;
        }

        _items[tail & _mask] = item;
        Volatile.Write(ref _tail, tail + 1);
        return true;
    }

    public bool TryDequeue(out T item)
    {
        var head = _head;
        if (head >= Volatile.Read(ref _tail))
        {
            item = default;
            return false;
        }

        item = _items[head & _mask];
        Volatile.Write(ref _head, head + 1);
        return true;
    }
}

/// <summary>Engine sink backed by a ring buffer plus a wake-up callback (e.g. an event handle).</summary>
public sealed class RingBufferSink : IEngineSink
{
    private readonly Action? _wake;

    public RingBufferSink(int capacity = 4096, Action? wake = null)
    {
        Queue = new SpscRingBuffer<EngineEvent>(capacity);
        _wake = wake;
    }

    public SpscRingBuffer<EngineEvent> Queue { get; }

    public bool Post(in EngineEvent e)
    {
        var ok = Queue.TryEnqueue(e);
        _wake?.Invoke();
        return ok;
    }
}
