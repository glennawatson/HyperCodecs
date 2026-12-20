// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Pcx;

/// <summary>Writes ZSoft PCX version 5 as run-length encoded 24-bit planar RGB.</summary>
internal static class PcxEncoder
{
    /// <summary>The largest image width whose even plane stride fits in a header word.</summary>
    private const int MaximumWidth = ushort.MaxValue - 1;

    /// <summary>The largest image height whose inclusive bottom coordinate fits in a header word.</summary>
    private const int MaximumHeight = ushort.MaxValue + 1;

    /// <summary>The number of raster bytes to keep on the stack for small scanlines.</summary>
    private const int StackRowBytes = 768;

    /// <summary>The largest byte count requested from the writer for raster output.</summary>
    private const int OutputChunkBytes = 16 * 1024;

    /// <summary>The high two bits that identify a run prefix rather than a literal.</summary>
    private const byte RunMarker = 0xC0;

    /// <summary>The largest repetition count that fits in the six bits of a run prefix.</summary>
    private const int MaximumRunLength = 0x3F;

    /// <summary>The byte count of a run prefix followed by its sample.</summary>
    private const int RunBytes = 2;

    /// <summary>Appends a run-length-compressed PCX image, preserving RGB values and discarding alpha.</summary>
    /// <param name="pixels">The exact packed top-down RGBA8 input with straight alpha.</param>
    /// <param name="size">The image dimensions, limited by the PCX header and the input span length.</param>
    /// <param name="destination">The receiver of the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is out of range or the span is not the exact raster length.</exception>
    /// <exception cref="InvalidDataException">The dimensions do not fit in one packed RGBA span.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ValidateInput(pixels, size, cancellationToken);
        Write(pixels, size, destination, cancellationToken);
    }

    /// <summary>Checks the PCX dimensions and input length before any output is written.</summary>
    /// <param name="pixels">The RGBA8 input.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    internal static void ValidateInput(ReadOnlySpan<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, MaximumWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, MaximumHeight);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Writes one complete PCX file from a validated raster.</summary>
    /// <param name="pixels">The RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var stride = (ushort)(size.Width + (size.Width & 1));
        PcxHeader.WriteRedGreenBlue(destination.GetSpan(PcxHeader.Length)[..PcxHeader.Length], size, stride);
        destination.Advance(PcxHeader.Length);
        WriteRaster(pixels, size.Width, stride, destination, cancellationToken);
    }

    /// <summary>Rents no more than one plane-packed scanline and writes every row through the same buffer.</summary>
    /// <param name="pixels">The exact packed RGBA8 raster.</param>
    /// <param name="width">The number of visible pixels per row.</param>
    /// <param name="stride">The padded byte count of a stored colour plane.</param>
    /// <param name="destination">The receiver of the encoded rows.</param>
    /// <param name="cancellationToken">Cancels at scanline boundaries.</param>
    private static void WriteRaster(ReadOnlySpan<byte> pixels, int width, int stride, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var rowBytes = stride * PcxHeader.RedGreenBluePlanes;
        if (rowBytes <= StackRowBytes)
        {
            Span<byte> row = stackalloc byte[StackRowBytes];
            WriteRows(pixels, width, stride, row[..rowBytes], destination, cancellationToken);
            return;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(rowBytes);
        try
        {
            WriteRows(pixels, width, stride, buffer.AsSpan(0, rowBytes), destination, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Converts and compresses one complete RGB scanline at a time.</summary>
    /// <param name="pixels">The exact packed RGBA8 raster.</param>
    /// <param name="width">The number of visible pixels per row.</param>
    /// <param name="stride">The padded byte count of a stored colour plane.</param>
    /// <param name="row">Reusable storage for the three padded colour planes.</param>
    /// <param name="destination">The receiver of the encoded rows.</param>
    /// <param name="cancellationToken">Cancels at scanline boundaries.</param>
    private static void WriteRows(
        ReadOnlySpan<byte> pixels,
        int width,
        int stride,
        Span<byte> row,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        const int BluePlane = PcxHeader.RedGreenBluePlanes - 1;
        var rowBytes = width * PixelSizes.RgbaBytes;
        var vectorize = Vector128.IsHardwareAccelerated;

        // Only the last byte of each plane can be padding. The conversion leaves it untouched.
        row[stride - 1] = 0;
        row[(BluePlane * stride) - 1] = 0;
        row[^1] = 0;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PcxEncoderPlanes.Write(pixels[..rowBytes], row, stride, vectorize);
            WriteScanline(row, destination, cancellationToken);
            pixels = pixels[rowBytes..];
        }
    }

    /// <summary>Run-length encodes one row, keeping the output writer's span requests bounded.</summary>
    /// <param name="row">The exact plane-packed scanline, including padding.</param>
    /// <param name="destination">The receiver of the encoded run-length tokens.</param>
    /// <param name="cancellationToken">Cancels between output chunks.</param>
    private static void WriteScanline(ReadOnlySpan<byte> row, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        // ZSoft PCX Technical Reference Manual, revision 5: Decoding .PCX Files.
        // A run may join colour planes, but it must end before the next scanline.
        while (!row.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var capacity = Math.Min(OutputChunkBytes, row.Length * RunBytes);
            var output = destination.GetSpan(capacity)[..capacity];
            var written = WriteRuns(ref row, output);
            destination.Advance(written);
        }
    }

    /// <summary>Writes complete tokens and leaves unwritten samples for the next destination span.</summary>
    /// <param name="source">The unread samples of the current scanline.</param>
    /// <param name="destination">Space for at least one complete run.</param>
    /// <returns>The number of encoded bytes written.</returns>
    private static int WriteRuns(ref ReadOnlySpan<byte> source, scoped Span<byte> destination)
    {
        var written = 0;
        while (!source.IsEmpty && written <= destination.Length - RunBytes)
        {
            var value = source[0];
            var count = RunLength(source, value);
            if (count != 1 || value >= RunMarker)
            {
                destination[written] = (byte)(RunMarker | count);
                written++;
            }

            destination[written] = value;
            written++;
            source = source[count..];
        }

        return written;
    }

    /// <summary>Counts consecutive copies of the first sample up to the PCX token limit.</summary>
    /// <param name="source">The nonempty unread samples of the current scanline.</param>
    /// <param name="value">The first sample of the run.</param>
    /// <returns>The number of samples in the run.</returns>
    private static int RunLength(ReadOnlySpan<byte> source, byte value)
    {
        if (source.Length == 1 || source[1] != value)
        {
            return 1;
        }

        // Skip the known equal pair before the BCL's SIMD-backed span search.
        var remaining = source[RunBytes..Math.Min(source.Length, MaximumRunLength)];
        var next = remaining.IndexOfAnyExcept(value);
        return RunBytes + (next < 0 ? remaining.Length : next);
    }
}
