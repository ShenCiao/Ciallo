using System.Runtime.Serialization;
using System.ComponentModel;
using System.Numerics;
using Avalonia.Input;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.GuiControl;
using R3;

namespace Ciallo.Tool;

[RegisterState, DataContract]
internal sealed partial class ResizeDocumentTool : InteractionScope, INotifyPropertyChanged
{
    [Substate] internal ResizeDocumentHover Hover = null!;
    [Substate] internal ResizeDocumentDrag Drag = null!;
    internal static BindableReactiveProperty<Bounds2D> Saved => Document.Get<DocumentSetting>().ArtboardBounds;
    internal static Bounds2D Paper
    {
        get => ToolRouting.CurrentCanvas!.BackgroundView.Bounds;
        set => ToolRouting.CurrentCanvas!.BackgroundView.Bounds = value;
    }
    [DataMember] public BindableReactiveProperty<bool> LockRatio { get; } = new(false);
    [DataMember] public BindableReactiveProperty<int> Anchor { get; } = new(4);
    internal override bool IsValid => Anchor.Value is >= 0 and <= 8;
    public static string[] AnchorGlyphs { get; } = ["↖", "↑", "↗", "←", "•", "→", "↙", "↓", "↘"];
    public bool EditingSize => InteractionManager.CurrentTool == this && !InteractionManager.IsCapturing;
    public Vector2 Size
    {
        get => _size;
        set
        {
            if (value == _size || !EditingSize) return;
            var bounds = Saved.Value;
            var size = FitSize(bounds.Size, value, LockRatio.Value, value.X != bounds.Size.X);
            var anchor = new Vector2(Anchor.Value % 3, Anchor.Value / 3) * .5f;
            Commit(Resize(bounds, size, anchor));
        }
    }
    public float DimensionLimit => MathF.Max(DocumentSetting.MaxReferenceDimension, MathF.Max(_size.X, _size.Y));
    private Vector2 _size = new(1920, 1080);
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Display(Bounds2D bounds)
    {
        if (_size == bounds.Size) return;
        _size = bounds.Size;
        PropertyChanged?.Invoke(this, new(nameof(DimensionLimit)));
        PropertyChanged?.Invoke(this, new(nameof(Size)));
    }
    internal void RefreshEditing() => PropertyChanged?.Invoke(this, new(nameof(EditingSize)));
    internal static Vector2 FitSize(Vector2 start, Vector2 wanted, bool uniform, bool useWidth)
    {
        var max = Vector2.Max(start, new(DocumentSetting.MaxReferenceDimension));
        if (uniform)
        {
            var ratio = useWidth ? wanted.X / start.X : wanted.Y / start.Y;
            // Legacy reference dimensions can be fractional. Always allow at least a one-pixel result.
            var upper = MathF.Min(max.X / start.X, max.Y / start.Y);
            var lower = MathF.Min(upper, MathF.Max(1 / start.X, 1 / start.Y));
            var scale = Math.Clamp(ratio, lower, upper);
            wanted = start * scale;
        }
        return Vector2.Clamp(Vector2.Round(wanted), Vector2.One, max);
    }
    internal static Bounds2D Resize(Bounds2D start, Vector2 size, Vector2 fixedFraction)
    {
        var min = start.Min + (start.Size - size) * fixedFraction;
        return new(min, min + size);
    }
    internal static void Commit(Bounds2D bounds)
    {
        if (bounds != Saved.Value) CommandBuffer.Begin(Document, "Resize document").Set(Saved, bounds).Commit();
    }
    internal static SelectionBox Box(Bounds2D bounds) => new(bounds.Size, Matrix3x2.CreateTranslation(bounds.Center), EdgeHandles: true);
    public override StandardCursorType PointerShape => (InteractionManager.IsCapturing ? Drag.Grip : Hover.Grip).Pointer(Matrix3x2.Identity);
    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this).InitialTransition(Hover);
        sm.Configure(Hover).PermitReentry(() => Saved)
            .PermitIf(Trigger.Press(MouseButton.Left), Drag, () => Hover.CanBegin(LatestCursor));
        sm.Configure(Drag).PermitEnd(Trigger.Release(MouseButton.Left), Hover).PermitStandardExits(Hover);
    }
}
