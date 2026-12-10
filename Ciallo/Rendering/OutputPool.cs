namespace Ciallo.Rendering;

// A Skia texture borrow is immutable. Its release callback, not the next paint frame,
// makes the attachment writable again. Call Dispose after the last producer submission retires.
internal sealed class OutputPool<T>(Func<T> create, Action<T> release) : IDisposable
{
    private readonly Stack<T> _free = [];
    private bool _closed;

    public void ReturnBorrowed(object value) => Return((T)value);

    public T Rent()
    {
        lock (_free)
            return _free.TryPop(out var value) ? value : create();
    }

    public void Return(T value)
    {
        lock (_free)
        {
            if (_closed)
                release(value);
            else
                _free.Push(value);
        }
    }

    public void Dispose()
    {
        lock (_free)
        {
            _closed = true;
            while (_free.TryPop(out var value))
                release(value);
        }
    }
}
