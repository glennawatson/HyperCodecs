// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images;

/// <summary>Looks up fixed-point linear light for eight-bit sRGB.</summary>
internal static class ImageAreaSrgb
{
    /// <summary>The linear white level, chosen so alpha-weighted sums fit in 64 bits.</summary>
    internal const uint LinearMaximum = 0x00FF_FFFF;

    /// <summary>The number of byte values.</summary>
    private const int ByteValues = byte.MaxValue + 1;

    /// <summary>The fixed-point linear values for straight sRGB.</summary>
    private static readonly uint[] Linear = BuildLinear();

    /// <summary>Gets the linear values indexed by straight sRGB sample.</summary>
    internal static ReadOnlySpan<uint> Straight => Linear;

    /// <summary>Looks up the alpha-weighted linear values for premultiplied sRGB.</summary>
    /// <param name="alpha">The source opacity.</param>
    /// <returns>The values indexed by premultiplied component.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<uint> Associated(byte alpha) => Premultiplied.Weighted.AsSpan(alpha * ByteValues, ByteValues);

    /// <summary>Builds the straight sRGB decode table.</summary>
    /// <returns>The fixed-point linear samples.</returns>
    private static uint[] BuildLinear()
    {
        var values = new uint[ByteValues];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = (uint)Math.Round(IccSrgbTransfer.Decode(index / (double)byte.MaxValue) * LinearMaximum);
        }

        return values;
    }

    /// <summary>Stores the table needed only for premultiplied input.</summary>
    private static class Premultiplied
    {
        /// <summary>The linear times alpha values, indexed by alpha followed by component.</summary>
        internal static readonly uint[] Weighted = BuildWeighted();

        /// <summary>Builds the premultiplied sRGB decode table.</summary>
        /// <returns>The alpha-weighted linear values.</returns>
        private static uint[] BuildWeighted()
        {
            var values = new uint[ByteValues * ByteValues];
            for (var alpha = 1; alpha < ByteValues; alpha++)
            {
                var row = values.AsSpan(alpha * ByteValues, ByteValues);
                var scale = alpha * (double)LinearMaximum;
                for (var sample = 1; sample < alpha; sample++)
                {
                    row[sample] = (uint)Math.Round(IccSrgbTransfer.Decode(sample / (double)alpha) * scale);
                }

                row[alpha..].Fill((uint)scale);
            }

            return values;
        }
    }
}
