// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Counts set or differing bits in packed black-one glyphs with zeroed row padding.</summary>
internal static class GlyphDifferences
{
    /// <summary>Counts the black samples of a glyph.</summary>
    /// <param name="pixels">The packed black-one rows.</param>
    /// <param name="cancellationToken">Cancels a large scan.</param>
    /// <returns>The number of black samples.</returns>
    internal static int CountInk(ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        const int ChunkLength = 4 * 1024;
        var count = 0;
        while (pixels.Length >= sizeof(ulong))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length & -sizeof(ulong), ChunkLength);
            var chunk = pixels[..length];
            for (var offset = 0; offset < chunk.Length; offset += sizeof(ulong))
            {
                count += BitOperations.PopCount(BinaryPrimitives.ReadUInt64LittleEndian(chunk[offset..]));
            }

            pixels = pixels[length..];
        }

        foreach (var pixel in pixels)
        {
            count += BitOperations.PopCount((uint)pixel);
        }

        return count;
    }

    /// <summary>Counts unequal samples, returning as soon as the bound is exceeded.</summary>
    /// <param name="left">The original glyph.</param>
    /// <param name="right">The possible representative of identical dimensions.</param>
    /// <param name="limit">The greatest accepted difference.</param>
    /// <param name="cancellationToken">Cancels comparison.</param>
    /// <returns>The exact distance if within the limit, or a greater value.</returns>
    internal static int Count(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, int limit, CancellationToken cancellationToken)
    {
        var count = 0;
        if (AdvSimd.IsSupported)
        {
            count = CountArm(ref left, ref right, limit, cancellationToken);
        }

        while (count <= limit && left.Length >= sizeof(ulong))
        {
            cancellationToken.ThrowIfCancellationRequested();
            count += BitOperations.PopCount(BinaryPrimitives.ReadUInt64LittleEndian(left) ^ BinaryPrimitives.ReadUInt64LittleEndian(right));
            left = left[sizeof(ulong)..];
            right = right[sizeof(ulong)..];
        }

        for (var index = 0; count <= limit && index < left.Length; index++)
        {
            count += BitOperations.PopCount((uint)(left[index] ^ right[index]));
        }

        return count;
    }

    /// <summary>Counts mismatches sixteen packed bytes at a time, using the Arm population count when it exists.</summary>
    /// <param name="left">The remaining original bytes.</param>
    /// <param name="right">The remaining candidate bytes.</param>
    /// <param name="limit">The largest accepted distance.</param>
    /// <param name="cancellationToken">Cancels comparison.</param>
    /// <returns>The distance for the consumed vectors.</returns>
    internal static int CountArm(ref ReadOnlySpan<byte> left, ref ReadOnlySpan<byte> right, int limit, CancellationToken cancellationToken)
    {
        var count = 0;
        var lanes = Vector128<byte>.Count;
        while (count <= limit && left.Length >= lanes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var difference = Vector128.Create(left) ^ Vector128.Create(right);
            count += AdvSimd.IsSupported
                ? Vector128.Sum(AdvSimd.PopCount(difference))
                : BitOperations.PopCount(difference.AsUInt64().GetElement(0)) + BitOperations.PopCount(difference.AsUInt64().GetElement(1));
            left = left[lanes..];
            right = right[lanes..];
        }

        return count;
    }
}
