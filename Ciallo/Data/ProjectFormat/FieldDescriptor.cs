using System.Data.Common;
using Frent;
using Frent.Core;

namespace Ciallo.Data;

internal abstract class ComponentDescriptor(string name)
{
    public string Name { get; } = name;
    public string TableName => "component_" + Name;
    public abstract IEnumerable<(string Name, string SqlType)> Columns { get; }
    public abstract bool Has(Entity entity);
    public abstract void Read(Entity entity, DbDataReader reader, ProjectReadContext context);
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
    public override bool Has(Entity entity) => entity.Has<T>();
    public override void Read(Entity entity, DbDataReader reader, ProjectReadContext context)
    {
        var component = new T();
        // Attach before reading so failure cleanup owns even a partially loaded component.
        entity.Add(component);
        for (int i = 0; i < _fields.Length; i++)
        {
            var field = _fields[i];
            try { field.Read(component, reader.IsDBNull(i + 1) ? null : reader.GetValue(i + 1), context); }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{Name}.{field.Name} (entity {reader.GetValue(0)}): {error.Message}", error);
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
    public abstract void Read(TComponent component, object? value, ProjectReadContext context);
    public abstract void Write(TComponent component, DuckDbBatchAppenderRow row, ProjectWriteContext context);
}

internal sealed class FieldDescriptor<TComponent, TValue>(
    string name, ProjectCodec<TValue> codec, Func<TComponent, TValue> get, Action<TComponent, TValue> set)
    : FieldDescriptor<TComponent>(name, codec.SqlType)
{
    public override void Read(TComponent component, object? value, ProjectReadContext context) =>
        set(component, codec.Read(value, context));
    public override void Write(TComponent component, DuckDbBatchAppenderRow row, ProjectWriteContext context) =>
        codec.Write(row, get(component), context);
}

internal sealed record ProjectReadContext(int Version, IReadOnlyDictionary<int, Entity> Entities)
{
    public Entity Resolve(object value) => Resolve(Convert.ToInt32(value));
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
