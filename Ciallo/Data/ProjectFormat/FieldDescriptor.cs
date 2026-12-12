using Frent;
using Frent.Core;

namespace Ciallo.Data;

internal abstract class ComponentDescriptor(string name)
{
    public string Name { get; } = name;
    public string TableName => "component_" + Name;
    public abstract IEnumerable<(string Name, string SqlType)> Columns { get; }
    public abstract void ReadRows(ProjectChunk chunk, ProjectReadContext context);
    public abstract void WriteRows(World world, DuckDbBatchAppender appender, ProjectWriteContext context);
}

internal sealed class ComponentDescriptor<T> : ComponentDescriptor where T : class, new()
{
    private readonly FieldDescriptor<T>[] _fields;
    public ComponentDescriptor(string name, FieldDescriptor<T>[] fields) : base(name)
    {
        Component.RegisterComponent<T>();
        _fields = fields;
    }
    public override IEnumerable<(string Name, string SqlType)> Columns => _fields.Select(f => (f.Name, f.SqlType));

    public override void ReadRows(ProjectChunk chunk, ProjectReadContext context)
    {
        var ids = chunk[0];
        var readers = new Action<T, ulong>[_fields.Length];
        for (int i = 0; i < _fields.Length; i++)
            readers[i] = _fields[i].Bind(chunk[i + 1], context);

        for (ulong row = 0; row < chunk.Count; row++)
        {
            int id = ids.Int32(row);
            var entity = context.Resolve(id);
            if (entity.Has<T>()) throw new InvalidDataException($"Duplicate {Name} component.");
            var component = new T();
            // Attach before reading so failure cleanup owns even a partially loaded component.
            entity.Add(component);
            for (int i = 0; i < readers.Length; i++)
            {
                try { readers[i](component, row); }
                catch (InvalidDataException error)
                {
                    throw new InvalidDataException($"{Name}.{_fields[i].Name} (entity {id}): {error.Message}", error);
                }
            }
        }
    }

    public override void WriteRows(World world, DuckDbBatchAppender appender, ProjectWriteContext context)
    {
        var query = world.CreateQuery().With<T>().Tagged<ToSerializeTag>().Build();
        foreach (var (entity, component) in query.EnumerateWithEntities<T>())
        {
            var row = appender.CreateRow();
            row.AppendValue(context.Resolve(entity));
            Write(component.Value, row, context);
            row.EndRow();
        }
    }

    public void Write(T component, DuckDbBatchAppenderRow row, ProjectWriteContext context)
    {
        foreach (var field in _fields) field.Write(component, row, context);
    }
}

internal abstract class FieldDescriptor<TComponent>(string name, string sqlType)
{
    public string Name { get; } = name;
    public string SqlType { get; } = sqlType;
    public abstract Action<TComponent, ulong> Bind(ProjectVector vector, ProjectReadContext context);
    public abstract void Write(TComponent component, DuckDbBatchAppenderRow row, ProjectWriteContext context);
}

internal sealed class FieldDescriptor<TComponent, TValue>(
    string name, ProjectCodec<TValue> codec, Func<TComponent, TValue> get, Action<TComponent, TValue> set)
    : FieldDescriptor<TComponent>(name, codec.SqlType)
{
    public override Action<TComponent, ulong> Bind(ProjectVector vector, ProjectReadContext context)
    {
        var read = codec.Bind(vector, context);
        return (component, row) => set(component, read(row));
    }

    public override void Write(TComponent component, DuckDbBatchAppenderRow row, ProjectWriteContext context) =>
        codec.Write(row, get(component), context);
}

internal sealed record ProjectReadContext(int Version, IReadOnlyDictionary<int, Entity> Entities)
{
    public Entity Resolve(int id)
    {
        return Entities.TryGetValue(id, out var entity) ? entity :
            throw new InvalidDataException($"Reference to missing entity {id}.");
    }
}

internal sealed class ProjectWriteContext(IReadOnlyDictionary<Entity, int> entities)
{
    public int Resolve(Entity entity) => entities.TryGetValue(entity, out var id) ? id :
        throw new InvalidDataException("Reference points outside the persisted document.");
}
