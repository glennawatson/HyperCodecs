// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images;

/// <summary>Subtracts matching byte lanes modulo 256 for TIFF and PNG predictors.</summary>
internal static class ImageByteDifference
{
    /// <summary>Writes the byte differences against an equal-sized predictor block.</summary>
    /// <param name="current">The current samples.</param>
    /// <param name="predictor">The predicted samples.</param>
    /// <param name="destination">Receives the differences.</param>
    /// <param name="vectorize">Whether to use hardware vector operations for this block.</param>
    internal static void Write(ReadOnlySpan<byte> current, ReadOnlySpan<byte> predictor, Span<byte> destination, bool vectorize)
    {
        var offset = 0;
        if (vectorize && Vector.IsHardwareAccelerated)
        {
            ref var currentStart = ref MemoryMarshal.GetReference(current);
            ref var predictorStart = ref MemoryMarshal.GetReference(predictor);
            ref var targetStart = ref MemoryMarshal.GetReference(destination);
            var width = Vector<byte>.Count;
            for (; offset <= destination.Length - width; offset += width)
            {
                var result = Vector.LoadUnsafe(ref currentStart, (nuint)offset) - Vector.LoadUnsafe(ref predictorStart, (nuint)offset);
                result.StoreUnsafe(ref targetStart, (nuint)offset);
            }
        }

        for (; offset < destination.Length; offset++)
        {
            destination[offset] = unchecked((byte)(current[offset] - predictor[offset]));
        }
    }
}
