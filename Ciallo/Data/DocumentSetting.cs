using Ciallo.Geometry;
using System.Numerics;
using System.Runtime.Serialization;
using Frent;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class DocumentSetting
{
    public const int MaxReferenceDimension = 16384;

    [DataMember] public BindableReactiveProperty<Guid> DocumentId { get; } = new(Guid.NewGuid());
    [DataMember] public BindableReactiveProperty<string> Name { get; } = new("");
    [DataMember] public BindableReactiveProperty<Bounds2D> ArtboardBounds { get; } = new(Bounds2D.Centered(new(1920, 1080)));
    [DataMember] public BindableReactiveProperty<Vector4> BackgroundColor { get; } = new(Vector4.One);
    public string FilePath { get; internal set; } = "";

    internal Subject<(Entity Before, Entity After)> MaskChanges { get; } = new();
    partial void DisposeRuntime() => MaskChanges.Dispose();

    internal void CopyFrom(DocumentSetting source)
    {
        DocumentId.Value = source.DocumentId.Value;
        Name.Value = source.Name.Value;
        ArtboardBounds.Value = source.ArtboardBounds.Value;
        BackgroundColor.Value = source.BackgroundColor.Value;
        FilePath = source.FilePath;
    }
}

