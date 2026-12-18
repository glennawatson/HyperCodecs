// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jbig;

/// <summary>Expands binary JBIG1 samples into packed, opaque RGBA8.</summary>
internal static class JbigPixels
{
    /// <summary>The number of samples to convert between cancellation checks.</summary>
    private const int BlockSamples = 4096;

    /// <summary>The little-endian red-green-blue-alpha foreground pixel.</summary>
    private const uint Black = 0xff000000;

    /// <summary>The little-endian red-green-blue-alpha background pixel.</summary>
    private const uint White = 0xffffffff;

    /// <summary>Replicates each gray sample into its red, green and blue channels.</summary>
    private static readonly Vector128<byte> RedGreenBlueIndices = Vector128.Create((byte)0x00, 0x00, 0x00, 0xff, 0x01, 0x01, 0x01, 0xff, 0x02, 0x02, 0x02, 0xff, 0x03, 0x03, 0x03, 0xff);

    /// <summary>Sets every alpha channel to opaque.</summary>
    private static readonly Vector128<byte> Opaque = Vector128.Create((byte)0x00, 0x00, 0x00, 0xff, 0x00, 0x00, 0x00, 0xff, 0x00, 0x00, 0x00, 0xff, 0x00, 0x00, 0x00, 0xff);

    /// <summary>Writes the image in raster order with foreground samples in black.</summary>
    /// <param name="samples">The unpacked binary samples.</param>
    /// <param name="destination">The packed RGBA8 output.</param>
    /// <param name="vectorize">Whether to use the vector loop.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    internal static void Write(ReadOnlySpan<byte> samples, Span<byte> destination, bool vectorize, CancellationToken cancellationToken)
    {
        while (!samples.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(BlockSamples, samples.Length);
            ConvertBlock(samples[..count], destination, vectorize);
            samples = samples[count..];
            destination = destination[(count * sizeof(uint))..];
        }
    }

    /// <summary>Converts a bounded group of samples without checking cancellation.</summary>
    /// <param name="source">The foreground flags.</param>
    /// <param name="destination">The RGBA8 output.</param>
    /// <param name="vectorize">Whether to use the vector loop.</param>
    private static void ConvertBlock(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize)
        {
            while (source.Length >= sizeof(uint))
            {
                var flags = Vector128.CreateScalar(MemoryMarshal.Read<uint>(source)).AsByte();
                var white = Vector128.Equals(flags, Vector128<byte>.Zero);
                (Vector128.Shuffle(white, RedGreenBlueIndices) | Opaque).StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[sizeof(uint)..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        while (!source.IsEmpty)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination, source[0] == 0 ? White : Black);
            source = source[1..];
            destination = destination[sizeof(uint)..];
        }
    }
}
