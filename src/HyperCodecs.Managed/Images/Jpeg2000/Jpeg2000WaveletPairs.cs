// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Restores the spatial order of two inverse wavelet phases.</summary>
internal static class Jpeg2000WaveletPairs
{
    /// <summary>Interleaves wavelet samples with the first phase at the row origin.</summary>
    /// <typeparam name="T">Integer or floating-point coefficients of 32 or 64 bits.</typeparam>
    /// <param name="first">The phase at the origin, possibly one sample longer than the other.</param>
    /// <param name="second">The alternating phase.</param>
    /// <param name="target">The independent interleaved destination.</param>
    internal static void Interleave<T>(ReadOnlySpan<T> first, ReadOnlySpan<T> second, Span<T> target)
        where T : unmanaged
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var width = Vector128<T>.Count;
            for (; index <= second.Length - width; index += width)
            {
                var offset = index + index;
                var even = Vector128.LoadUnsafe(in first[index]).AsByte();
                var odd = Vector128.LoadUnsafe(in second[index]).AsByte();
                if (Unsafe.SizeOf<T>() == sizeof(long))
                {
                    VectorZip.LowerPairs(even.AsSingle(), odd.AsSingle()).As<float, T>().StoreUnsafe(ref target[offset]);
                    VectorZip.UpperPairs(even.AsSingle(), odd.AsSingle()).As<float, T>().StoreUnsafe(ref target[offset + width]);
                }
                else
                {
                    VectorZip.LowerDoubleWords(even, odd).As<byte, T>().StoreUnsafe(ref target[offset]);
                    VectorZip.UpperDoubleWords(even, odd).As<byte, T>().StoreUnsafe(ref target[offset + width]);
                }
            }
        }

        for (; index < second.Length; index++)
        {
            var offset = index + index;
            target[offset] = first[index];
            target[offset + 1] = second[index];
        }

        if (first.Length != second.Length)
        {
            target[index + index] = first[^1];
        }
    }
}
