// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Sgi;

/// <summary>Writes lossless SGI images with bottom-up, verbatim RGBA planes.</summary>
internal static class SgiEncoder
{
    /// <summary>Moves the first byte of four packed pixels to the first four byte lanes.</summary>
    private static readonly Vector128<byte> PlaneIndices =
        Vector128.Create((byte)0x00, 0x04, 0x08, 0x0C, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0);

    /// <summary>Appends an SGI image without converting the colour or alpha samples.</summary>
    /// <param name="pixels">The exact packed, top-down, straight RGBA8 raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The receiver of the encoded file.</param>
    /// <param name="cancellationToken">Cancels between channel rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension exceeds the SGI 16-bit limit or the raster length is incorrect.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, (int)ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, (int)ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));

        SgiHeader.WriteRedGreenBlueAlpha8(destination.GetSpan(SgiHeader.Length)[..SgiHeader.Length], size);
        destination.Advance(SgiHeader.Length);
        for (var channel = 0; channel < ImageSize.PixelBytes; channel++)
        {
            WritePlane(pixels, size, channel, destination, cancellationToken);
        }
    }

    /// <summary>Writes a complete channel with the bottom row first.</summary>
    /// <param name="pixels">The packed RGBA8 raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="channel">The RGBA byte offset to extract.</param>
    /// <param name="destination">The writer receiving the channel rows.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WritePlane(ReadOnlySpan<byte> pixels, ImageSize size, int channel, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var rowBytes = size.Width * ImageSize.PixelBytes;
        var indices = PlaneIndices + Vector128.Create((byte)channel);
        for (var y = size.Height - 1; y >= 0; y--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.Slice(y * rowBytes, rowBytes);
            var plane = destination.GetSpan(size.Width)[..size.Width];
            GatherRow(row, plane, channel, indices);
            destination.Advance(size.Width);
        }
    }

    /// <summary>Extracts the selected channel without writing beyond the row.</summary>
    /// <param name="source">The packed RGBA8 row.</param>
    /// <param name="destination">The exact channel row.</param>
    /// <param name="channel">The offset of the selected byte in a scalar pixel.</param>
    /// <param name="indices">The SIMD byte indices for that channel.</param>
    private static void GatherRow(ReadOnlySpan<byte> source, Span<byte> destination, int channel, Vector128<byte> indices)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            while (destination.Length >= sizeof(uint))
            {
                var packed = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var samples = Vector128.Shuffle(packed, indices).AsUInt32().ToScalar();
                MemoryMarshal.Write(destination, samples);
                source = source[Vector128<byte>.Count..];
                destination = destination[sizeof(uint)..];
            }
        }

        for (var x = 0; x < destination.Length; x++)
        {
            destination[x] = source[(x * ImageSize.PixelBytes) + channel];
        }
    }
}
