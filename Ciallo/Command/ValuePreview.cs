using R3;

namespace Ciallo.Command;

/// <summary>A live property edit. Disposing an unfinished preview cancels it.</summary>
public sealed class ValuePreview<T> : IDisposable
{
    private readonly CommandManager _history;
    private readonly ReactiveProperty<T> _property;
    private readonly string _name;
    private readonly T _start;
    private bool _finished;
    internal ValuePreview(CommandManager history, ReactiveProperty<T> property, string name) =>
        (_history, _property, _name, _start) = (history, property, name, property.Value);
    public void Update(T value)
    {
        ObjectDisposedException.ThrowIf(_finished, this);
        _property.Value = value;
    }
    public void Commit()
    {
        ObjectDisposedException.ThrowIf(_finished, this);
        _finished = true;
        _history.EndPreview();
        if (PropertyChange<T>.Between(_property, _start, _property.Value) is { } change)
            _history.RecordPreview(_name, change);
    }
    public void Cancel()
    {
        if (_finished) return;
        _finished = true;
        _property.Value = _start;
        _history.EndPreview();
    }
    public void Dispose() => Cancel();
}
