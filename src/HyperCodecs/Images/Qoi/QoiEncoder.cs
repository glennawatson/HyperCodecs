// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Qoi;

/// <summary>Writes packed, straight RGBA8 pixels as a QOI image without converting samples.</summary>
internal static class QoiEncoder
{
    /// <summary>The largest output chunk, an RGBA literal with its tag.</summary>
    private const int MaximumChunkLength = ImageSize.PixelBytes + 1;

    /// <summary>The largest legal run; the last two run tags encode literals instead.</summary>
    private const int MaximumRun = QoiImage.RedGreenBlueTag - QoiImage.RunStart;

    /// <summary>The maximum number of chunks to write between cancellation checks.</summary>
    private const int BatchChunks = 1024;

    /// <summary>Appends one QOI image, preserving all four channels.</summary>
    /// <param name="pixels">The exact packed, top-down RGBA8 raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The receiver of the encoded bytes.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        WriteHeader(size, destination);
        var remaining = MemoryMarshal.Cast<byte, uint>(pixels);
        Span<uint> index = stackalloc uint[QoiImage.IndexLength];
        index.Clear();
        var previous = QoiPixel.Initial;
        while (!remaining.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var capacity = Math.Min(BatchChunks, remaining.Length) * MaximumChunkLength;
            var output = destination.GetSpan(capacity);
            var written = WriteBatch(ref remaining, ref previous, index, output);
            destination.Advance(written);
        }

        cancellationToken.ThrowIfCancellationRequested();
        destination.Write(QoiImage.EndMarker);
    }

    /// <summary>Writes the dimensions and the RGBA and sRGB metadata.</summary>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The receiver of the header bytes.</param>
    private static void WriteHeader(ImageSize size, IBufferWriter<byte> destination)
    {
        var header = destination.GetSpan(QoiImage.HeaderLength);
        QoiImage.Signature.CopyTo(header);
        BinaryPrimitives.WriteUInt32BigEndian(header[QoiImage.WidthOffset..], (uint)size.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[QoiImage.HeightOffset..], (uint)size.Height);
        header[QoiImage.ChannelsOffset] = ImageSize.PixelBytes;
        header[QoiImage.ColorSpaceOffset] = 0;
        destination.Advance(QoiImage.HeaderLength);
    }

    /// <summary>Emits a bounded group of QOI chunks without resetting prediction or the index.</summary>
    /// <param name="pixels">The unread native-endian pixels.</param>
    /// <param name="previous">The last pixel encoded, with red in the low byte.</param>
    /// <param name="index">The index of previous packed pixels.</param>
    /// <param name="output">Room for the group's largest possible output.</param>
    /// <returns>The byte count of the written chunks.</returns>
    private static int WriteBatch(ref ReadOnlySpan<uint> pixels, ref uint previous, scoped Span<uint> index, scoped Span<byte> output)
    {
        var written = 0;
        for (var chunk = 0; chunk < BatchChunks && !pixels.IsEmpty; chunk++)
        {
            var nativePixel = pixels[0];
            var pixel = NativeWords.Reorder(nativePixel);
            var slot = QoiPixel.Hash(pixel) & QoiImage.ShortPayload;
            var cached = index[slot];
            index[slot] = pixel;
            if (pixel == previous)
            {
                var count = CountRun(pixels, nativePixel);
                output[written] = (byte)(QoiImage.RunStart + count - 1);
                written++;
                pixels = pixels[count..];
                continue;
            }

            written += WriteChangedPixel(output[written..], previous, pixel, cached, slot);
            previous = pixel;
            pixels = pixels[1..];
        }

        return written;
    }

    /// <summary>Counts equal pixels, up to the largest QOI run.</summary>
    /// <param name="pixels">The unread native-endian pixels.</param>
    /// <param name="pixel">The first pixel in the run.</param>
    /// <returns>The number of pixels to encode in this run.</returns>
    private static int CountRun(ReadOnlySpan<uint> pixels, uint pixel)
    {
        var length = Math.Min(pixels.Length, MaximumRun);

        // IndexOfAnyExcept uses SIMD for longer spans and scalar code for the tail.
        var different = pixels[1..length].IndexOfAnyExcept(pixel);
        return different < 0 ? length : different + 1;
    }

    /// <summary>Writes an index hit or the smallest colour chunk that preserves the pixel.</summary>
    /// <param name="output">Room for one RGBA literal and its tag.</param>
    /// <param name="previous">The preceding packed pixel.</param>
    /// <param name="pixel">The current packed pixel.</param>
    /// <param name="cached">The previously indexed pixel for this slot.</param>
    /// <param name="slot">The hash slot of the pixel.</param>
    /// <returns>The byte count of the chunk.</returns>
    private static int WriteChangedPixel(Span<byte> output, uint previous, uint pixel, uint cached, int slot)
    {
        if (pixel == cached)
        {
            output[0] = (byte)slot;
            return 1;
        }

        if (!QoiPixel.AlphaChanged(previous, pixel))
        {
            return QoiPixel.WriteRedGreenBlueChange(previous, pixel, output);
        }

        output[0] = QoiImage.RedGreenBlueAlphaTag;
        BinaryPrimitives.WriteUInt32LittleEndian(output[1..], pixel);
        return MaximumChunkLength;
    }
}
