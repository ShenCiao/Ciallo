using Avalonia.Controls;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.GuiBinding;
using Ciallo.Widget;

namespace Ciallo.GuiControl;

internal sealed partial class NavigatorPanel : UserControl, IDisposable
{
    private readonly IDisposable _connection = R3.Disposable.Empty;

    public NavigatorPanel()
    {
        InitializeComponent();
        if (Design.IsDesignMode)
        {
            Zoom.Value = 100;
            Paper.Color = System.Numerics.Vector4.One;
        }
    }

    public NavigatorPanel(DocumentCanvas canvas) : this()
    {
        bool reading = false;
        (float Zoom, float Rotation, bool MirrorX, bool MirrorY) shown = default;
        Preview.Connect(canvas, ReadCamera);
        Preview.PointerWheelChanged += (_, e) =>
        {
            canvas.StepCamera(canvas.ViewSize / 2, zoomFactor: MathF.Pow(1 + AppPreference.MouseWheelZoomFactor.Value, (float)e.Delta.Y));
            e.Handled = true;
        };
        ShowGuide.PropertyChanged += (_, e) =>
        {
            if (e.Property == MenuItem.IsCheckedProperty) Preview.SetGuideVisible(ShowGuide.IsChecked);
        };
        Paper.PaletteDocument = canvas.Document;
        var paperBinding = UndoField.Bind(Paper, ColorPickerButton.ColorProperty, canvas.Document.Get<DocumentSetting>().BackgroundColor,
            canvas.Document.Get<CommandManager>(), "Background", CommitPolicy.Separate);
        Zoom.PropertyChanged += (_, e) =>
        {
            if (!reading && e.Property == NumberSlider.ValueProperty)
            {
                shown = default; // Re-read even if typed input clamps to the current camera zoom.
                SetZoom((float)(Zoom.Value / 100));
            }
        };
        Rotation.PropertyChanged += (_, e) =>
        {
            if (!reading && e.Property == NumberSlider.ValueProperty)
                canvas.SetCamera(canvas.Camera with { Rotation = float.DegreesToRadians((float)Rotation.Value) });
        };
        Actual.Click += (_, _) => SetZoom(1);
        Fit.Click += (_, _) => canvas.SetCamera(null);
        ZoomIn.Click += (_, _) => StepZoom(1);
        ZoomOut.Click += (_, _) => StepZoom(-1);
        RotateLeft.Click += (_, _) => StepRotation(-1);
        RotateRight.Click += (_, _) => StepRotation(1);
        Upright.Click += (_, _) => canvas.SetCamera(canvas.Camera with { Rotation = 0 });
        FlipX.IsCheckedChanged += (_, _) => { if (!reading) canvas.SetCamera(canvas.Camera with { MirrorX = FlipX.IsChecked == true }); };
        FlipY.IsCheckedChanged += (_, _) => { if (!reading) canvas.SetCamera(canvas.Camera with { MirrorY = FlipY.IsChecked == true }); };
        AttachedToVisualTree += (_, _) => { canvas.ViewChanged += ReadCamera; ReadCamera(); };
        DetachedFromVisualTree += (_, _) => canvas.ViewChanged -= ReadCamera;
        _connection = R3.Disposable.Create(() =>
        {
            canvas.ViewChanged -= ReadCamera;
            paperBinding.Dispose();
            Preview.Dispose();
        });

        void StepZoom(int sign) => canvas.StepCamera(canvas.ViewSize / 2, zoomFactor: MathF.Pow(2, sign * .5f));
        void SetZoom(float zoom) => canvas.SetCamera(canvas.Camera with { Zoom = MathF.Max(zoom, Rendering.CanvasCamera.MinZoom) });
        void StepRotation(int sign) => canvas.StepCamera(canvas.ViewSize / 2, radians: sign * float.DegreesToRadians(15));
        void ReadCamera()
        {
            if (!IsEffectivelyVisible) return;
            Preview.RefreshGuide();
            var camera = canvas.Camera;
            var values = (camera.Zoom, camera.Rotation, camera.MirrorX, camera.MirrorY);
            if (values == shown) return;
            shown = values;
            reading = true;
            Zoom.Value = 100d * camera.Zoom;
            Rotation.Value = Math.IEEERemainder(float.RadiansToDegrees(camera.Rotation), 360);
            FlipX.IsChecked = camera.MirrorX;
            FlipY.IsChecked = camera.MirrorY;
            reading = false;
        }
    }

    public void Dispose() => _connection.Dispose();
}
