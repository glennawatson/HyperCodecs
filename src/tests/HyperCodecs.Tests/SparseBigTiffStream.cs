// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Provides a single-strip BigTIFF with its directory and pixels beyond the 32-bit offset limit.</summary>
internal sealed class SparseBigTiffStream : Stream
{
    /// <summary>The position of the first image directory.</summary>
    private const long DirectoryOffset = 0x1_0000_0010;

    /// <summary>The strip offset, relative to the directory.</summary>
    private const int StripOffset = 208;

    /// <summary>The maximum distance to read ahead from the header.</summary>
    private const int HeaderReadAhead = 1 << 20;

    /// <summary>The optional variant of the default RGB directory.</summary>
    private readonly byte[]? _directory;

    /// <summary>The optional strip bytes for a supplied compressed image.</summary>
    private readonly byte[]? _strip;

    /// <summary>Initializes a new instance of the <see cref="SparseBigTiffStream"/> class for an RGB pixel.</summary>
    internal SparseBigTiffStream()
        : this(false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SparseBigTiffStream"/> class with optional YCbCr sampling.</summary>
    /// <param name="subsampled">Whether the strip uses the default 2-by-2 sampling.</param>
    internal SparseBigTiffStream(bool subsampled)
    {
        if (!subsampled)
        {
            return;
        }

        const int EntryBytes = 20;
        const int EntryValueOffset = 12;
        const int PhotometricIndex = 4;
        const int StripBytesIndex = 8;
        const int LumaChroma = 6;
        _directory = Directory.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(_directory.AsSpan(sizeof(ulong) + (PhotometricIndex * EntryBytes) + EntryValueOffset), LumaChroma);
        BinaryPrimitives.WriteUInt64LittleEndian(_directory.AsSpan(sizeof(ulong) + (StripBytesIndex * EntryBytes) + EntryValueOffset), (ulong)ChromaPixel.Length);
    }

    /// <summary>Initializes a new instance of the <see cref="SparseBigTiffStream"/> class with one complete JPEG strip.</summary>
    /// <param name="jpeg">The RGB interchange JPEG bytes.</param>
    /// <param name="size">The JPEG frame dimensions.</param>
    internal SparseBigTiffStream(byte[] jpeg, ImageSize size)
        : this(jpeg, size, TiffCompression.Jpeg)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SparseBigTiffStream"/> class with one JPEG or fax strip.</summary>
    /// <param name="strip">The compressed strip bytes.</param>
    /// <param name="size">The visible packed image dimensions.</param>
    /// <param name="compression">The TIFF compression number.</param>
    internal SparseBigTiffStream(byte[] strip, ImageSize size, uint compression)
    {
        const int BitsIndex = 2;
        const int CompressionIndex = 3;
        const int PhotometricIndex = 4;
        const int SamplesIndex = 6;
        const int StripRowsIndex = 7;
        const int StripBytesIndex = 8;
        const int EntrySize = 20;
        const int CountOffset = sizeof(ulong) + sizeof(uint);
        _strip = strip;
        _directory = Directory.ToArray();
        WriteValue(_directory, 0, (ulong)size.Width);
        WriteValue(_directory, 1, (ulong)size.Height);
        WriteValue(_directory, CompressionIndex, compression);
        WriteValue(_directory, StripRowsIndex, (ulong)size.Height);
        WriteValue(_directory, StripBytesIndex, (ulong)strip.Length);
        if (!TiffCompression.IsFax(compression))
        {
            return;
        }

        BinaryPrimitives.WriteUInt64LittleEndian(_directory.AsSpan(CountOffset + (BitsIndex * EntrySize)), 1);
        WriteValue(_directory, BitsIndex, 1);
        WriteValue(_directory, PhotometricIndex, (ulong)TiffPhotometric.WhiteIsZero);
        WriteValue(_directory, SamplesIndex, 1);
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => true;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => DirectoryOffset + StripOffset + Pixels.Length;

    /// <inheritdoc />
    public override long Position { get; set; }

    /// <summary>Gets the little-endian BigTIFF header with an eight-byte first directory offset.</summary>
    private static ReadOnlySpan<byte> Header =>
        [0x49, 0x49, 0x2B, 0x00, 0x08, 0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00];

    /// <summary>Gets the directory containing an uncompressed RGB strip.</summary>
    private static ReadOnlySpan<byte> Directory =>
    [
        0x09, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,

        // Width, height and three inline BitsPerSample values.
        0x00, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x01, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x02, 0x01, 0x03, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x08, 0x00, 0x08, 0x00, 0x08, 0x00, 0x00, 0x00,

        // Uncompressed RGB, with an inline LONG8 strip offset.
        0x03, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x06, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x11, 0x01, 0x10, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xE0, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,

        // Samples per pixel, rows per strip and LONG8 strip byte count.
        0x15, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x16, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x17, 0x01, 0x10, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
    ];

    /// <summary>Gets the uncompressed RGB sample.</summary>
    private static ReadOnlySpan<byte> Pixel => [0x29, 0x8C, 0xD3];

    /// <summary>Gets a YCbCr unit with three padded luma samples and neutral chroma.</summary>
    private static ReadOnlySpan<byte> ChromaPixel => [0x64, 0xFF, 0xFF, 0xFF, 0x80, 0x80];

    /// <summary>Gets the samples for the directory variant.</summary>
    private ReadOnlySpan<byte> Pixels
    {
        get
        {
            if (_strip is { } strip)
            {
                return strip;
            }

            return _directory is null ? Pixel : ChromaPixel;
        }
    }

    /// <inheritdoc />
    public override void Flush() => throw new NotSupportedException();

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Read the test stream asynchronously.");

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The reader does not skip the sparse gap.</exception>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Position >= HeaderReadAhead && Position < DirectoryOffset)
        {
            throw new InvalidOperationException("Seek to the TIFF directory instead of reading the sparse gap.");
        }

        var count = (int)Math.Min(buffer.Length, Math.Max(0, Length - Position));
        var output = buffer.Span[..count];
        output.Clear();
        CopyOverlap(Header, 0, output, Position);
        CopyOverlap(_directory is null ? Directory : _directory, DirectoryOffset, output, Position);
        CopyOverlap(Pixels, DirectoryOffset + StripOffset, output, Position);
        Position += count;
        return ValueTask.FromResult(count);
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        var start = origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => Position,
            SeekOrigin.End => Length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };
        Position = checked(start + offset);
        return Position;
    }

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <summary>Sets the little-endian inline value of a directory field.</summary>
    /// <param name="directory">The writable BigTIFF directory.</param>
    /// <param name="index">The tag index.</param>
    /// <param name="value">The inline integer.</param>
    private static void WriteValue(Span<byte> directory, int index, ulong value)
    {
        const int EntryBytes = 20;
        const int ValueOffset = 12;
        BinaryPrimitives.WriteUInt64LittleEndian(directory[(sizeof(ulong) + (index * EntryBytes) + ValueOffset)..], value);
    }

    /// <summary>Copies the bytes of a region that fall in the current read window.</summary>
    /// <param name="source">The region's bytes.</param>
    /// <param name="sourceOffset">The region's position in the file.</param>
    /// <param name="destination">The current read buffer.</param>
    /// <param name="destinationOffset">The current read position.</param>
    private static void CopyOverlap(ReadOnlySpan<byte> source, long sourceOffset, Span<byte> destination, long destinationOffset)
    {
        var start = Math.Max(sourceOffset, destinationOffset);
        var end = Math.Min(sourceOffset + source.Length, destinationOffset + destination.Length);
        if (start < end)
        {
            source.Slice((int)(start - sourceOffset), (int)(end - start)).CopyTo(destination[(int)(start - destinationOffset)..]);
        }
    }
}
