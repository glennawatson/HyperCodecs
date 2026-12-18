// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Loads level-shifted grayscale blocks (T.81 F.1.1.3).</summary>
internal static class JpegEncoderGray
{
    /// <summary>The level shift for an eight-bit sample.</summary>
    private const int Center = 128;

    /// <summary>Loads one component block, extending each partial edge.</summary>
    /// <param name="raster">The grayscale pixels and their visible layout.</param>
    /// <param name="left">The first column.</param>
    /// <param name="top">The first row.</param>
    /// <param name="samples">The centered samples in row order.</param>
    internal static void ReadBlock(JpegEncoderRaster raster, int left, int top, Span<float> samples)
    {
        left = Math.Min(left, raster.Size.Width - 1);
        var width = Math.Min(raster.Size.Width - left, JpegDiscreteCosineTransformOrder.Side);
        var vector = width == JpegDiscreteCosineTransformOrder.Side && Vector128.IsHardwareAccelerated;
        var firstRow = Math.Min(top, raster.Size.Height - 1);
        var rows = Math.Min(raster.Size.Height - firstRow, JpegDiscreteCosineTransformOrder.Side);
        var offset = (firstRow * raster.Stride) + left;
        for (var y = 0; y < rows; y++)
        {
            var source = raster.Pixels.Slice(offset, width);
            offset += raster.Stride;
            var target = samples.Slice(y * JpegDiscreteCosineTransformOrder.Side, JpegDiscreteCosineTransformOrder.Side);
            if (vector)
            {
                ReadVector(source, target);
            }
            else
            {
                ReadScalar(source, target);
            }
        }

        if (rows < JpegDiscreteCosineTransformOrder.Side)
        {
            JpegEncoderEdges.RepeatLastRow(samples, rows);
        }
    }

    /// <summary>Widens eight bytes and applies the level shift in parallel.</summary>
    /// <param name="source">One full row of the block.</param>
    /// <param name="target">The eight centered results.</param>
    private static void ReadVector(ReadOnlySpan<byte> source, Span<float> target)
    {
        var row = Vector64.LoadUnsafe(ref MemoryMarshal.GetReference(source));
        var words = Vector128.WidenLower(Vector128.Create(row, Vector64<byte>.Zero));
        var center = Vector128.Create(Center);
        ref var output = ref MemoryMarshal.GetReference(target);
        Vector128.ConvertToSingle(Vector128.WidenLower(words).AsInt32() - center).StoreUnsafe(ref output);
        Vector128.ConvertToSingle(Vector128.WidenUpper(words).AsInt32() - center).StoreUnsafe(ref output, (nuint)Vector128<float>.Count);
    }

    /// <summary>Applies the level shift and repeats the last sample when the source is short.</summary>
    /// <param name="source">At least one sample from the block row.</param>
    /// <param name="target">The eight centered results.</param>
    private static void ReadScalar(ReadOnlySpan<byte> source, Span<float> target)
    {
        for (var x = 0; x < source.Length; x++)
        {
            target[x] = source[x] - Center;
        }

        target[source.Length..].Fill(source[^1] - Center);
    }
}
