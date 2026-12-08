// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images;

/// <summary>Changes the polarity of packed image samples without expanding them.</summary>
internal static class PackedByteRows
{
    /// <summary>Complements packed bytes in complete SIMD groups and handles a scalar tail.</summary>
    /// <param name="source">The source bytes.</param>
    /// <param name="destination">The equally sized output, which may be the same span.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    internal static void CopyInverted(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        const int CheckMask = 0xFF;
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var input = MemoryMarshal.Cast<byte, Vector<byte>>(source);
            var output = MemoryMarshal.Cast<byte, Vector<byte>>(destination);
            for (var vectorIndex = 0; vectorIndex < input.Length; vectorIndex++)
            {
                if ((vectorIndex & CheckMask) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                output[vectorIndex] = ~input[vectorIndex];
            }

            index = input.Length * Vector<byte>.Count;
        }

        for (; index < source.Length; index++)
        {
            if ((index & CheckMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            destination[index] = (byte)~source[index];
        }
    }
}
