// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Ktx;

/// <summary>Checks KTX file lengths and offsets before indexing spans.</summary>
internal static class KtxBounds
{
    /// <summary>Converts an unsigned file value into an index.</summary>
    /// <param name="value">The file offset, size, or dimension.</param>
    /// <returns>The bounded value.</returns>
    /// <exception cref="InvalidDataException">The value exceeds the supported span length.</exception>
    internal static int Index(ulong value) => value <= int.MaxValue
        ? (int)value
        : throw new InvalidDataException("A KTX offset or size exceeds the supported range.");

    /// <summary>Computes the checked sum of two file lengths.</summary>
    /// <param name="left">The first length.</param>
    /// <param name="right">The second length.</param>
    /// <returns>The bounded result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Add(int left, int right) => Index((ulong)left + (uint)right);

    /// <summary>Computes the checked product of two file dimensions.</summary>
    /// <param name="left">The first dimension.</param>
    /// <param name="right">The second dimension.</param>
    /// <returns>The bounded result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Multiply(int left, int right) => Index((ulong)left * (uint)right);

    /// <summary>Rounds a file offset up to a boundary.</summary>
    /// <param name="offset">The file offset.</param>
    /// <param name="alignment">The required alignment.</param>
    /// <returns>The aligned offset.</returns>
    internal static int Align(int offset, int alignment)
    {
        var remainder = offset % alignment;
        return remainder == 0 ? offset : Add(offset, alignment - remainder);
    }

    /// <summary>Returns the requested bytes or reports truncation.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="offset">The starting offset.</param>
    /// <param name="length">The requested byte length.</param>
    /// <returns>The validated file slice.</returns>
    /// <exception cref="InvalidDataException">The requested range lies outside the file.</exception>
    internal static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> source, int offset, int length)
    {
        if ((uint)offset > (uint)source.Length || (uint)length > (uint)(source.Length - offset))
        {
            throw new InvalidDataException("Truncated KTX data.");
        }

        return source.Slice(offset, length);
    }

    /// <summary>Checks that bytes inserted for alignment are zero.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="offset">The unaligned offset.</param>
    /// <param name="alignedOffset">The aligned offset.</param>
    /// <exception cref="InvalidDataException">The padding is truncated or contains nonzero bytes.</exception>
    internal static void ZeroPadding(ReadOnlySpan<byte> source, int offset, int alignedOffset)
    {
        if (Slice(source, offset, alignedOffset - offset).ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException("KTX alignment padding must be zero.");
        }
    }
}
