using System.Runtime.CompilerServices;
using Ciallo.Data;

namespace Ciallo.Rendering;

// Active scene snapshots retain ImageTexture through the last GPU submission. A texture then
// follows the managed image lifetime, or the shorter lifetime of a standalone render device.
internal sealed class ImageTextureCache<T>(Func<ImageTexture,T> upload, Action<T> release) : DeviceResourceCache<ImageTexture,T>(release) where T : notnull
{
    public T Get(ImageTexture image) => Get(image,(long)image.Width * image.Height * 4, upload);
}

internal class DeviceResourceCache<TKey,T>(Action<T> release) : IDisposable where TKey : class where T : notnull
{
    private readonly ConditionalWeakTable<TKey, Entry> _entries = new();
    private readonly Dictionary<T,long> _handles = [];
    private sealed class Entry(DeviceResourceCache<TKey,T> owner, T value)
    {
        public T Value => value;
        ~Entry() => owner.Retire(value);
    }
    public bool Contains(TKey key) => _entries.TryGetValue(key, out _);
    public T Get(TKey key, long bytes, Func<TKey,T> upload)
    {
        lock (_handles)
        {
            if (_entries.TryGetValue(key, out var existing)) return existing.Value;
            var handle = upload(key);
            _handles.Add(handle, bytes);
            GC.AddMemoryPressure(bytes);
            _entries.Add(key, new(this, handle));
            return handle;
        }
    }
    private void Retire(T texture)
    {
        lock (_handles) if (_handles.Remove(texture, out long bytes))
        {
            release(texture);
            GC.RemoveMemoryPressure(bytes);
        }
    }
    public void Dispose()
    {
        lock (_handles)
        {
            foreach (var entry in _entries) GC.SuppressFinalize(entry.Value);
            _entries.Clear();
            foreach (var (texture, bytes) in _handles)
            {
                release(texture);
                GC.RemoveMemoryPressure(bytes);
            }
            _handles.Clear();
        }
    }
}
