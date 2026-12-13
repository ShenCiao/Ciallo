using Frent;

namespace Ciallo;

public static class EntityExtension
{
    /// <summary>Dispose with the entity, not when it leaves the document for undo.</summary>
    public static T AddTo<T>(this T disposable, Entity entity) where T : IDisposable
    {
        entity.OnDelete += _ => disposable.Dispose();
        return disposable;
    }
}
