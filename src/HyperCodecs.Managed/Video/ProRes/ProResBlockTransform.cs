// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.ProRes;

/// <summary>Builds frequency-major quantized coefficient arrays as specified by SMPTE RDD 36 §§7.2–7.5.</summary>
internal static class ProResBlockTransform
{
    /// <summary>The chroma-neutral midpoint of an unsigned ten-bit sample.</summary>
    private const short Midpoint = 512;

    /// <summary>Gets the scan position of every natural-order frequency in RDD 36 Figure 4.</summary>
    private static ReadOnlySpan<byte> Scan =>
    [
        0x00, 0x01, 0x04, 0x05, 0x10, 0x11, 0x15, 0x16,
        0x02, 0x03, 0x06, 0x07, 0x12, 0x14, 0x17, 0x1C,
        0x08, 0x09, 0x0C, 0x0D, 0x13, 0x18, 0x1B, 0x1D,
        0x0A, 0x0B, 0x0E, 0x0F, 0x19, 0x1A, 0x1E, 0x1F,
        0x20, 0x21, 0x25, 0x26, 0x2D, 0x2E, 0x35, 0x36,
        0x22, 0x24, 0x27, 0x2C, 0x2F, 0x34, 0x37, 0x3C,
        0x23, 0x28, 0x2B, 0x30, 0x33, 0x38, 0x3B, 0x3D,
        0x29, 0x2A, 0x31, 0x32, 0x39, 0x3A, 0x3E, 0x3F,
    ];

    /// <summary>Transforms blocks in the component layout from SMPTE RDD 36 Figures 6 and 7.</summary>
    /// <param name="plane">The component source plane.</param>
    /// <param name="slice">The macroblock position and width.</param>
    /// <param name="blockColumns">One for chroma or two for luma.</param>
    /// <param name="factors">The reciprocal quantization steps in natural order.</param>
    /// <param name="scanned">The destination in frequency, macroblock, then block order.</param>
    internal static void TransformSlice(
        ProResPlane plane,
        ProResSlice slice,
        int blockColumns,
        ReadOnlySpan<float> factors,
        Span<int> scanned)
    {
        var blockCount = scanned.Length / JpegDiscreteCosineTransformOrder.Coefficients;
        var blocksPerMacroblock = blockCount / slice.Macroblocks;
        var macroblockWidth = blockColumns * JpegDiscreteCosineTransformOrder.Side;
        var originY = slice.Y * ProResPictureLayout.MacroblockSide;
        Span<float> samples = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        Span<int> coefficients = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        for (var index = 0; index < blockCount; index++)
        {
            var block = index % blocksPerMacroblock;
            var x = ((slice.X + (index / blocksPerMacroblock)) * macroblockWidth) + ((block % blockColumns) * JpegDiscreteCosineTransformOrder.Side);
            var y = originY + ((block / blockColumns) * JpegDiscreteCosineTransformOrder.Side);
            LoadBlock(plane, x, y, samples, Vector128.IsHardwareAccelerated);
            JpegForwardDiscreteCosineTransform.Transform(samples, factors, coefficients);
            ScanBlock(coefficients, scanned[index..], blockCount);
        }
    }

    /// <summary>Centers an 8×8 input block, extending the final row and column at display edges.</summary>
    /// <param name="plane">The source plane.</param>
    /// <param name="x">The horizontal block start in samples.</param>
    /// <param name="y">The vertical block start in samples.</param>
    /// <param name="destination">The centred sample block in row order.</param>
    /// <param name="vectorize">Whether full blocks may be loaded with vectors.</param>
    internal static void LoadBlock(ProResPlane plane, int x, int y, Span<float> destination, bool vectorize)
    {
        var useVector = vectorize && x <= plane.Width - JpegDiscreteCosineTransformOrder.Side;
        for (var row = 0; row < JpegDiscreteCosineTransformOrder.Side; row++)
        {
            var source = plane.GetPaddedRow(y + row);
            var target = destination.Slice(row * JpegDiscreteCosineTransformOrder.Side, JpegDiscreteCosineTransformOrder.Side);
            if (useVector)
            {
                LoadVectorRow(source[x..], target);
            }
            else
            {
                LoadPaddedRow(source, x, target);
            }
        }
    }

    /// <summary>Converts eight unsigned ten-bit samples to centred floats.</summary>
    /// <param name="source">At least eight input samples.</param>
    /// <param name="destination">The eight centred samples.</param>
    private static void LoadVectorRow(ReadOnlySpan<ushort> source, Span<float> destination)
    {
        var samples = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source)).AsInt16() - Vector128.Create(Midpoint);
        Vector128.ConvertToSingle(Vector128.WidenLower(samples)).StoreUnsafe(ref MemoryMarshal.GetReference(destination));
        Vector128.ConvertToSingle(Vector128.WidenUpper(samples)).StoreUnsafe(ref MemoryMarshal.GetReference(destination[Vector128<float>.Count..]));
    }

    /// <summary>Repeats the last source sample when the block reaches the right padding.</summary>
    /// <param name="source">The display-width row.</param>
    /// <param name="x">The horizontal offset within the row.</param>
    /// <param name="destination">One centred row in the block.</param>
    private static void LoadPaddedRow(ReadOnlySpan<ushort> source, int x, Span<float> destination)
    {
        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = source[Math.Min(x + index, source.Length - 1)] - Midpoint;
        }
    }

    /// <summary>Interleaves one transformed block into the frequency-major slice array.</summary>
    /// <param name="source">The quantized frequencies in natural order.</param>
    /// <param name="target">The slice array starting at this block's DC slot.</param>
    /// <param name="stride">The number of blocks in the component slice.</param>
    private static void ScanBlock(ReadOnlySpan<int> source, Span<int> target, int stride)
    {
        var scan = Scan;
        for (var frequency = 0; frequency < scan.Length; frequency++)
        {
            target[scan[frequency] * stride] = source[frequency];
        }
    }
}
