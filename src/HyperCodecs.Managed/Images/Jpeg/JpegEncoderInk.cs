// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Reads packed ink into inverted, level-shifted planes for standalone Adobe JPEG.</summary>
internal static class JpegEncoderInk
{
    /// <summary>The maximum inverted sample minus the T.81 eight-bit level shift.</summary>
    private const int Center = sbyte.MaxValue;

    /// <summary>The number of bits in each packed channel.</summary>
    private const int ByteBits = 8;

    /// <summary>Reads all four CMYK planes, or only K if the caller supplies one block.</summary>
    /// <param name="raster">The packed CMYK raster.</param>
    /// <param name="left">The first column of the block.</param>
    /// <param name="top">The first row of the block.</param>
    /// <param name="samples">One or four full-resolution component blocks.</param>
    internal static void ReadBlock(JpegEncoderRaster raster, int left, int top, Span<float> samples)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        const int Channels = JpegEncoderSampling.InkComponents;
        var first = samples.Length == JpegDiscreteCosineTransformOrder.Coefficients ? JpegEncoderSampling.BlackComponent : 0;
        left = Math.Min(left, raster.Size.Width - 1);
        var width = Math.Min(raster.Size.Width - left, Side);
        var rowBytes = width * Channels;
        var vector = width == Side && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian;
        for (var y = 0; y < Side; y++)
        {
            var row = Math.Min(top + y, raster.Size.Height - 1);
            var offset = (row * raster.Stride) + (left * Channels);
            var input = raster.Pixels.Slice(offset, rowBytes);
            var output = samples[(y * Side)..];
            if (vector)
            {
                ReadVector(input, output, first);
            }
            else
            {
                ReadScalar(input, output, first, width);
            }
        }
    }

    /// <summary>Reads a full-width row in native lanes, widening one channel at a time.</summary>
    /// <param name="input">The eight packed pixels.</param>
    /// <param name="output">The first row position in each output plane.</param>
    /// <param name="first">The first requested channel.</param>
    private static void ReadVector(ReadOnlySpan<byte> input, Span<float> output, int first)
    {
        if (Vector256.IsHardwareAccelerated)
        {
            ReadWide(input, output, first);
            return;
        }

        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        ref var source = ref MemoryMarshal.GetReference(MemoryMarshal.Cast<byte, uint>(input));
        ref var target = ref MemoryMarshal.GetReference(output);
        var lower = Vector128.LoadUnsafe(ref source);
        var upper = Vector128.LoadUnsafe(ref source, (nuint)Vector128<uint>.Count);
        var mask = Vector128.Create((uint)byte.MaxValue);
        var center = Vector128.Create(Center);
        for (var component = first; component < JpegEncoderSampling.InkComponents; component++)
        {
            var shift = component * ByteBits;
            var offset = (nuint)((component - first) * Block);
            Vector128.ConvertToSingle(center - ((lower >>> shift) & mask).AsInt32()).StoreUnsafe(ref target, offset);
            Vector128.ConvertToSingle(center - ((upper >>> shift) & mask).AsInt32()).StoreUnsafe(ref target, offset + (nuint)Vector128<float>.Count);
        }
    }

    /// <summary>Widens inverted ink values for all eight pixels with a single vector load.</summary>
    /// <param name="input">The eight packed pixels.</param>
    /// <param name="output">The first row position in each output plane.</param>
    /// <param name="first">The first requested channel.</param>
    private static void ReadWide(ReadOnlySpan<byte> input, Span<float> output, int first)
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        var packed = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(MemoryMarshal.Cast<byte, uint>(input)));
        ref var target = ref MemoryMarshal.GetReference(output);
        var mask = Vector256.Create((uint)byte.MaxValue);
        var center = Vector256.Create(Center);
        for (var component = first; component < JpegEncoderSampling.InkComponents; component++)
        {
            var ink = ((packed >>> (component * ByteBits)) & mask).AsInt32();
            Vector256.ConvertToSingle(center - ink).StoreUnsafe(ref target, (nuint)((component - first) * Block));
        }
    }

    /// <summary>Reads a partial row, extending the last available sample in each plane.</summary>
    /// <param name="input">The available packed pixels.</param>
    /// <param name="output">The first row position in each output plane.</param>
    /// <param name="first">The first requested channel.</param>
    /// <param name="width">The number of available pixels.</param>
    private static void ReadScalar(ReadOnlySpan<byte> input, Span<float> output, int first, int width)
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        for (var component = first; component < JpegEncoderSampling.InkComponents; component++)
        {
            var row = output.Slice((component - first) * Block, JpegDiscreteCosineTransformOrder.Side);
            for (var x = 0; x < width; x++)
            {
                row[x] = Center - input[(x * JpegEncoderSampling.InkComponents) + component];
            }

            row[width..].Fill(row[width - 1]);
        }
    }
}
