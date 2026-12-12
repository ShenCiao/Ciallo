using System.Runtime.InteropServices;
using Avalonia;
using Ciallo.Data;
using Ciallo.Diagnostics;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Ciallo.Rendering;

// The ANGLE device is borrowed, not recreated. Readbacks are only for frozen previews/exports;
// presentation never maps or copies the main canvas back to system memory.
internal sealed class Dx11GraphicsDevice : SharedGraphicsDevice
{
    internal readonly ID3D11Device Native;
    internal readonly Dx11SubmissionThread Submission;
    private readonly ID3D11DeviceContext _immediate;

    public Dx11GraphicsDevice(nint device, Dx11SubmissionThread submission)
    {
        Marshal.AddRef(device);
        Native = new(device);
        Submission = submission;
        _immediate = Native.ImmediateContext;
        using var protection = _immediate.QueryInterface<ID3D11Multithread>();
        protection.SetMultithreadProtected(true);
    }

    public override GraphicsApi Api => GraphicsApi.Direct3D11;
    public override string AdapterName => GraphicsBackend.WindowsAdapter;
    public override nint DeviceHandle => Native.NativePointer;
    public override nint QueueHandle => _immediate.NativePointer;

    public override IDisposable AcquireQueue() =>
        throw new NotSupportedException("D3D11 submissions run on the ANGLE thread, not under a queue lease.");

    internal void Execute(ID3D11CommandList commands)
    {
        System.Diagnostics.Debug.Assert(Submission.CheckAccess());
        _immediate.ExecuteCommandList(commands, true); // Restore ANGLE's cached D3D state.
    }

    public override void Dispose() => Native.Dispose();

    internal override FrameReadback CreateReadback(int width, int height) =>
        new Readback(this, width, height);

    internal override void Prepare(ImageTexture image) =>
        Submission.Invoke(() => image.PrepareDx11(frame =>
        {
            using var read = CreateReadback(image.Width, image.Height);
            var pixels = new byte[checked(image.Width * image.Height * 4)];
            read.Read(frame, pixels);
            return pixels;
        }));

    private sealed class Readback(Dx11GraphicsDevice gpu, int width, int height)
        : FrameReadback(gpu)
    {
        private readonly Dx11Paint _paint = new(gpu.Native);
        private readonly ID3D11Texture2D _rgba = gpu.Native.CreateTexture2D(
            new Texture2DDescription(
                Format.R8G8B8A8_UNorm,
                (uint)width,
                (uint)height,
                1,
                1,
                BindFlags.None,
                ResourceUsage.Staging,
                CpuAccessFlags.Read
            )
        );

        protected override unsafe void Render(CanvasSubmission frame, Span<byte> rgba)
        {
            var layers = _paint.Canvas(frame, frame.Camera);
            var output = _paint.ResolveOffscreen(layers, new(width, height));
            _paint.Context.CopyResource(_rgba, output.Texture);
            MappedSubresource data;
            using (var list = _paint.Context.FinishCommandList(false))
                data = gpu.Submission.Invoke(() =>
                {
                    gpu.Execute(list);
                    Dx11Trace.Mark(0, 0, Dx11Phase.MapBegin);
                    var mapped = gpu._immediate.Map(_rgba, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                    Dx11Trace.Mark(0, 0, Dx11Phase.MapEnd);
                    return mapped;
                });
            // Only this readback owns the staging texture. Copy on the caller, not the GUI thread.
            try
            {
                for (int row = 0; row < height; row++)
                    new ReadOnlySpan<byte>(
                        (byte*)data.DataPointer + row * data.RowPitch,
                        width * 4
                    ).CopyTo(rgba.Slice(row * width * 4));
            }
            finally
            {
                gpu.Submission.Invoke(() => gpu._immediate.Unmap(_rgba, 0));
            }
            _paint.Reclaim();
        }

        protected override void ReleaseOutput()
        {
            _rgba.Dispose();
            _paint.Dispose();
        }
    }
}
