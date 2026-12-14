using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;

namespace Ciallo.Imaging;

// Non-interlaced, straight sRGB RGBA8. One zlib stream spans all rows and IDAT chunks.
internal sealed class PngScanlineWriter : IDisposable
{
    private const int ChunkSize = 64 * 1024;
    private readonly Stream _file;
    private readonly MemoryStream _compressed = new();
    private readonly ZLibStream _zlib;
    private readonly Crc32 _crc = new();
    private uint _left;

    public PngScanlineWriter(Stream file, int width, int height)
    {
        _file = file;
        file.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        ((ReadOnlySpan<byte>)[8, 6, 0, 0, 0]).CopyTo(header[8..]);
        Chunk("IHDR"u8, header);
        Chunk("sRGB"u8, [0]);
        _zlib = new(_compressed, CompressionLevel.Optimal, leaveOpen: true);
    }

    // Consumes the caller's pixels in place. Sub prediction continues across fragments of the same row.
    public void WritePixels(Span<byte> pixels, bool startOfRow)
    {
        if (startOfRow) { _zlib.WriteByte(1); _left = 0; }
        while (!pixels.IsEmpty)
        {
            var part = pixels[..Math.Min(pixels.Length, ChunkSize)];
            uint last = BinaryPrimitives.ReadUInt32LittleEndian(part[^4..]);
            for (int i = part.Length - 1; i >= 4; i--) part[i] -= part[i - 4];
            for (int i = 0; i < 4; i++) part[i] -= (byte)(_left >> (8 * i));
            _left = last;
            _zlib.Write(part);
            if (_compressed.Length >= ChunkSize) Drain();
            pixels = pixels[part.Length..];
        }
    }

    public void Finish()
    {
        _zlib.Dispose();
        Drain();
        Chunk("IEND"u8, []);
    }
    private void Drain()
    {
        if (_compressed.Length == 0) return;
        Chunk("IDAT"u8, _compressed.GetBuffer().AsSpan(0, (int)_compressed.Length));
        _compressed.SetLength(0);
    }
    private void Chunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        _file.Write(word); _file.Write(type); _file.Write(data);
        _crc.Append(type); _crc.Append(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, _crc.GetCurrentHashAsUInt32());
        _file.Write(word); _crc.Reset();
    }
    public void Dispose() { _zlib.Dispose(); _compressed.Dispose(); }
}
