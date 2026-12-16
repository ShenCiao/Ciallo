using System.Numerics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.VisualTree;
using Ciallo.Data;
using R3;
using SkiaSharp;

namespace Ciallo.GuiControl;

internal sealed class BrushMarker : Control
{
    // The same brush choices can appear simultaneously in different tool surfaces.
    public static readonly AttachedProperty<bool> ShowProperty =
        AvaloniaProperty.RegisterAttached<BrushMarker, Control, bool>("Show", inherits: true);
    public static bool GetShow(Control control) => control.GetValue(ShowProperty);
    public static void SetShow(Control control, bool value) => control.SetValue(ShowProperty, value);

    private IDisposable? _binding;
    private ImageTexture? _texture;
    private Vector4 _tint;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Bind();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _binding?.Dispose();
        _binding = null;
        _texture = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if ((change.Property == DataContextProperty || change.Property == ShowProperty) && this.IsAttachedToVisualTree())
            Bind();
    }

    private void Bind()
    {
        _binding?.Dispose();
        _binding = null;
        _texture = null;
        InvalidateVisual();
        if (!GetShow(this) || DataContext is not BrushChoice choice) return;
        var brush = choice.Brush.Get<FillBrushSetting>();
        _binding = brush.MarkerTexture.CombineLatest(brush.MarkerColor, (texture, tint) => (texture, tint))
            .Subscribe(value =>
            {
                (_texture, _tint) = value;
                InvalidateVisual();
            });
    }

    public override void Render(DrawingContext context)
    {
        if (_texture is null) return;
        var side = Math.Min(Bounds.Width, Bounds.Height);
        context.Custom(new DrawMarker(new Rect(Bounds.Size).CenterRect(new Rect(0, 0, side, side)), _texture, _tint));
    }

    private sealed record DrawMarker(Rect Bounds, ImageTexture Texture, Vector4 Tint) : ICustomDrawOperation
    {
        private static readonly ConditionalWeakTable<ImageTexture, SKImage> Images = new();
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => Equals(other as DrawMarker);
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            using var lease = ((ISkiaSharpApiLeaseFeature)context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature))!).Lease();
            var image = Images.GetValue(Texture, static t => SKImage.FromPixelCopy(
                new SKImageInfo(t.Width, t.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul), t.Pixels));
            // Match the canvas: multiply the source RGB in linear space, retaining its own alpha.
            var c = Tint.SrgbToLinear();
            using var decode = SKColorFilter.CreateSrgbToLinearGamma();
            using var multiply = SKColorFilter.CreateColorMatrix([
                c.X, 0, 0, 0, 0,
                0, c.Y, 0, 0, 0,
                0, 0, c.Z, 0, 0,
                0, 0, 0, c.W, 0]);
            using var encode = SKColorFilter.CreateLinearToSrgbGamma();
            using var tinted = SKColorFilter.CreateCompose(multiply, decode);
            using var filter = SKColorFilter.CreateCompose(encode, tinted);
            using var paint = new SKPaint { ColorFilter = filter };
            lease.SkCanvas.DrawImage(image, Bounds.ToSKRect(), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        }
    }
}
