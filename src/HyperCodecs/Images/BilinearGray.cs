// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Resamples a single-channel gray raster.</summary>
internal static class BilinearGray
{
    /// <summary>Produces one horizontal tile of a gray output row.</summary>
    /// <param name="top">The first source row.</param>
    /// <param name="bottom">The second source row.</param>
    /// <param name="columns">The horizontal contributors.</param>
    /// <param name="destination">Receives one gray byte per output pixel.</param>
    /// <param name="vertical">The weight of the second source row.</param>
    /// <param name="vectorize">Whether to use hardware vector operations.</param>
    internal static void Write(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, ReadOnlySpan<BilinearSample> columns, Span<byte> destination, float vertical, bool vectorize)
    {
        var index = vectorize ? WriteVectors(top, bottom, columns, destination, vertical) : 0;
        for (; index < columns.Length; index++)
        {
            var (first, second, weight) = columns[index];
            var a = float.Lerp(top[first], top[second], weight);
            var b = float.Lerp(bottom[first], bottom[second], weight);
            destination[index] = (byte)MathF.Round(float.Lerp(a, b, vertical));
        }
    }

    /// <summary>Gathers neighbouring pixels and interpolates complete groups of four output samples.</summary>
    /// <param name="top">The first source row.</param>
    /// <param name="bottom">The second source row.</param>
    /// <param name="columns">The horizontal contributors.</param>
    /// <param name="destination">Receives the packed output.</param>
    /// <param name="vertical">The weight of the second source row.</param>
    /// <returns>The number of output pixels written.</returns>
    private static int WriteVectors(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, ReadOnlySpan<BilinearSample> columns, Span<byte> destination, float vertical)
    {
        const int SecondLane = 2;
        const int LastLane = 3;
        var output = MemoryMarshal.Cast<byte, uint>(destination);
        var stride = Vector128<float>.Count;
        var rowWeight = Vector128.Create(vertical);
        var offset = 0;
        for (var group = 0; group < output.Length; group++)
        {
            var a = columns[offset];
            var b = columns[offset + 1];
            var c = columns[offset + SecondLane];
            var d = columns[offset + LastLane];
            var weight = Vector128.Create(a.Weight, b.Weight, c.Weight, d.Weight);
            var first = BilinearVectors.Lerp(
                Vector128.ConvertToSingle(Vector128.Create((int)top[a.First], top[b.First], top[c.First], top[d.First])),
                Vector128.ConvertToSingle(Vector128.Create((int)top[a.Second], top[b.Second], top[c.Second], top[d.Second])),
                weight);
            var last = BilinearVectors.Lerp(
                Vector128.ConvertToSingle(Vector128.Create((int)bottom[a.First], bottom[b.First], bottom[c.First], bottom[d.First])),
                Vector128.ConvertToSingle(Vector128.Create((int)bottom[a.Second], bottom[b.Second], bottom[c.Second], bottom[d.Second])),
                weight);
            output[group] = BilinearVectors.Pack(BilinearVectors.Lerp(first, last, rowWeight));
            offset += stride;
        }

        return offset;
    }
}
