using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Media;
using Ciallo.Rendering;
using SkiaSharp;

namespace Ciallo.Data;

/// <summary>An immutable image shared by the paint renderer, Avalonia and the document model.</summary>
[JsonConverter(typeof(ImageTextureJsonConverter))]
public sealed class ImageTexture : IImage
{
    internal static Action<ImageTexture>? QueueUpload { private get; set; }
    private readonly object _bitmapLock = new();
    private byte[]? _pixels;
    private CanvasSubmission? _viewport;
    private Func<byte[]>? _readback;
    private readonly SharedGraphicsDevice? _sourceDevice;
    public int Width { get; }
    public int Height { get; }
    public Size Size => new(Width, Height);
    public ReadOnlySpan<byte> Pixels => _pixels ?? ReadPixels();
    internal uint Levels => 1u + (uint)System.Numerics.BitOperations.Log2((uint)Math.Max(Width, Height));

    internal ImageTexture(CanvasSubmission viewport, SharedGraphicsDevice? device)
    {
        (Width, Height) = (viewport.Size.Width, viewport.Size.Height);
        _viewport = viewport;
        _sourceDevice = device;
    }

    private SharedGraphicsDevice SourceDevice => _sourceDevice ?? GraphicsBackend.Device.GetAwaiter().GetResult();

    private byte[] ReadPixels()
    {
        if (Volatile.Read(ref _readback) is null)
            SourceDevice.Prepare(this);
        if (Volatile.Read(ref _pixels) is { } pixels) return pixels;
        var bytes = Volatile.Read(ref _readback)!();
        return Interlocked.CompareExchange(ref _pixels, bytes, null) ?? bytes;
    }

    // Called once by the device texture cache. Drop the source scene once its image exists.
    internal T Materialize<T>(SharedGraphicsDevice device, Func<CanvasSubmission,T> render, Func<T> upload, Func<T,byte[]> read)
    {
        if (Volatile.Read(ref _viewport) is not { } viewport || device != SourceDevice) return upload();
        var result = render(viewport);
        Volatile.Write(ref _readback, () => read(result));
        Volatile.Write(ref _viewport, null);
        return result;
    }

    public void Draw(DrawingContext context, Rect source, Rect destination)
    {
        if (GraphicsBackend.UseWindowsDx11 && Volatile.Read(ref _pixels) != null)
        {
            context.DrawImage(WindowsBitmap, source, destination);
            return;
        }
        context.Custom(new DrawTexture(this, source, destination));
    }
    // First materialization is serialized by the ANGLE submission thread.
    internal void PrepareDx11(Func<CanvasSubmission, byte[]> render)
    {
        if (_viewport is not { } frame) return;
        Volatile.Write(ref _pixels, render(frame));
        _viewport = null;
    }

    internal Avalonia.Media.Imaging.Bitmap WindowsBitmap
    {
        get
        {
            // ReadPixels can wait for the compositor, which can itself request this bitmap.
            var pixels = Volatile.Read(ref _pixels) ?? ReadPixels();
            lock (_bitmapLock) return _uiBitmap ??= CreateUiBitmap(pixels);
        }
    }
    private Avalonia.Media.Imaging.Bitmap? _uiBitmap;
    private unsafe Avalonia.Media.Imaging.Bitmap CreateUiBitmap(byte[] rgba)
    {
        fixed (byte* data = rgba)
            return new(Avalonia.Platform.PixelFormat.Rgba8888, Avalonia.Platform.AlphaFormat.Unpremul,
                (nint)data, new(Width, Height), new(96, 96), checked(Width * 4));
    }

    public ImageTexture(int width, int height, ReadOnlySpan<byte> rgba)
        : this(width, height, rgba.ToArray()) { }

    private ImageTexture(int width, int height, byte[] rgba)
    {
        if (width <= 0 || height <= 0 || rgba.Length != checked(width * height * 4))
            throw new ArgumentException("Image dimensions must match the RGBA pixel buffer.");
        Width = width;
        Height = height;
        _pixels = rgba;
        QueueUpload?.Invoke(this);
    }

    /// <summary>Decodes the first frame of a raster image. The caller owns the stream.</summary>
    public static ImageTexture Load(Stream stream) => Load(stream, int.MaxValue);

    internal static ImageTexture Load(Stream stream, int maxDimension, bool brushMask = false)
    {
        using var input = new SKManagedStream(stream, disposeManagedStream: false);
        using var codec = SKCodec.Create(input)
            ?? throw new InvalidDataException("Unsupported or invalid image.");
        if (codec.Info.Width > maxDimension || codec.Info.Height > maxDimension)
            throw new InvalidDataException($"Image is {codec.Info.Width} × {codec.Info.Height}; maximum canvas dimension is {maxDimension}.");
        var info = new SKImageInfo(
            codec.Info.Width,
            codec.Info.Height,
            SKColorType.Rgba8888,
            SKAlphaType.Unpremul
        );
        if (brushMask)
        {
            using var bitmap = new SKBitmap(info);
            RequireDecoded(codec.GetPixels(info, bitmap.GetPixels()));
            return CreateBrushMask(bitmap);
        }

        var pixels = new byte[checked((int)info.BytesSize64)];
        RequireDecoded(codec.GetPixels(info, pixels));
        return new ImageTexture(info.Width, info.Height, pixels);
    }

    private static void RequireDecoded(SKCodecResult result)
    {
        if (result != SKCodecResult.Success)
            throw new InvalidDataException($"Cannot decode image: {result}.");
    }

    // A stamp is a scalar mask. Only the finished square mask is published to the upload queue.
    private static ImageTexture CreateBrushMask(SKBitmap decoded)
    {
        int size = Math.Min(256, Math.Max(decoded.Width, decoded.Height));
        using var scaled = decoded.Resize(decoded.Info.WithSize(size, size), new SKSamplingOptions(SKFilterMode.Linear));
        var rgba = scaled.GetPixelSpan().ToArray();
        for (int i = 0; i < rgba.Length; i += 4)
        {
            byte gray = (byte)
                MathF.Round(.2126f * rgba[i] + .7152f * rgba[i + 1] + .0722f * rgba[i + 2]);
            rgba[i] = rgba[i + 1] = rgba[i + 2] = gray;
            rgba[i + 3] = 255;
        }
        return new(size, size, rgba);
    }

    public ImageTexture RotateClockwise()
    {
        var pixels = Pixels;
        var result = new byte[pixels.Length];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
            pixels
                .Slice((y * Width + x) * 4, 4)
                .CopyTo(result.AsSpan((x * Height + Height - 1 - y) * 4, 4));
        return new ImageTexture(Height, Width, result);
    }

    public byte[] EncodePng()
    {
        var info = new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        Pixels.CopyTo(bitmap.GetPixelSpan());
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    public ImageTexture InvertRgb()
    {
        var result = Pixels.ToArray();
        for (var i = 0; i < result.Length; i += 4)
        {
            result[i] = (byte)(255 - result[i]);
            result[i + 1] = (byte)(255 - result[i + 1]);
            result[i + 2] = (byte)(255 - result[i + 2]);
        }
        return new ImageTexture(Width, Height, result);
    }
}
