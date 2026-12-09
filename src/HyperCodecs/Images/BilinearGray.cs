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
            var topBlend = float.Lerp(top[first], top[second], weight);
            var bottomBlend = float.Lerp(bottom[first], bottom[second], weight);
            destination[index] = (byte)MathF.Round(float.Lerp(topBlend, bottomBlend, vertical));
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
            var firstColumn = columns[offset];
            var secondColumn = columns[offset + 1];
            var thirdColumn = columns[offset + SecondLane];
            var fourthColumn = columns[offset + LastLane];
            var weight = Vector128.Create(firstColumn.Weight, secondColumn.Weight, thirdColumn.Weight, fourthColumn.Weight);
            var first = BilinearVectors.LinearInterpolation(
                Vector128.ConvertToSingle(Vector128.Create((int)top[firstColumn.First], top[secondColumn.First], top[thirdColumn.First], top[fourthColumn.First])),
                Vector128.ConvertToSingle(Vector128.Create((int)top[firstColumn.Second], top[secondColumn.Second], top[thirdColumn.Second], top[fourthColumn.Second])),
                weight);
            var last = BilinearVectors.LinearInterpolation(
                Vector128.ConvertToSingle(Vector128.Create((int)bottom[firstColumn.First], bottom[secondColumn.First], bottom[thirdColumn.First], bottom[fourthColumn.First])),
                Vector128.ConvertToSingle(Vector128.Create((int)bottom[firstColumn.Second], bottom[secondColumn.Second], bottom[thirdColumn.Second], bottom[fourthColumn.Second])),
                weight);
            output[group] = BilinearVectors.Pack(BilinearVectors.LinearInterpolation(first, last, rowWeight));
            offset += stride;
        }

        return offset;
    }
}
