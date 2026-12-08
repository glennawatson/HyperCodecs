// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using static HyperCodecs.Images.LumaChroma601Weights;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Converts straight RGB to centered, full-range JFIF samples (T.871 §7).</summary>
internal static class JpegEncoderColours
{
    /// <summary>The level shift for an eight-bit integer sample.</summary>
    private const int Center = 128;

    /// <summary>The greatest centered eight-bit sample.</summary>
    private const int Upper = Center - 1;

    /// <summary>The green-byte position in a little-endian RGBA word.</summary>
    private const int GreenShift = 8;

    /// <summary>The blue-byte position in a little-endian RGBA word.</summary>
    private const int BlueShift = 16;

    /// <summary>The second component's offset in the block buffer.</summary>
    private const int ChromaBlueOffset = JpegDiscreteCosineTransformOrder.Coefficients;

    /// <summary>The third component's offset in the block buffer.</summary>
    private const int ChromaRedOffset = ChromaBlueOffset + JpegDiscreteCosineTransformOrder.Coefficients;

    /// <summary>The byte offset of blue in a packed RGBA pixel.</summary>
    private const int BlueChannel = 2;

    /// <summary>Gets the luma row, including the level shift.</summary>
    private static JpegEncoderWeights Luma => new(LumaRed, LumaGreen, LumaBlue, -Center);

    /// <summary>Gets the blue-difference row with the chroma bias canceled by the level shift.</summary>
    private static JpegEncoderWeights ChromaBlue => new(BlueDifferenceRed, BlueDifferenceGreen, PositiveChromaWeight, 0);

    /// <summary>Gets the red-difference row with the chroma bias canceled by the level shift.</summary>
    private static JpegEncoderWeights ChromaRed => new(PositiveChromaWeight, RedDifferenceGreen, RedDifferenceBlue, 0);

    /// <summary>Loads three component blocks and replicates right and bottom edges for partial blocks.</summary>
    /// <param name="raster">The pixels, dimensions and input layout.</param>
    /// <param name="left">The first column of the block.</param>
    /// <param name="top">The first row of the block.</param>
    /// <param name="samples">Three 8-by-8 planes in Y, Cb, Cr order.</param>
    internal static void ReadBlock(JpegEncoderRaster raster, int left, int top, Span<float> samples)
    {
        left = Math.Min(left, raster.Size.Width - 1);
        var width = Math.Min(raster.Size.Width - left, JpegDiscreteCosineTransformOrder.Side);
        var rowBytes = width * raster.Layout.BytesPerPixel;
        var vector = width == JpegDiscreteCosineTransformOrder.Side && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian;
        var firstRow = Math.Min(top, raster.Size.Height - 1);
        var rows = Math.Min(raster.Size.Height - firstRow, JpegDiscreteCosineTransformOrder.Side);
        var offset = (firstRow * raster.Stride) + (left * raster.Layout.BytesPerPixel);
        for (var y = 0; y < rows; y++)
        {
            var source = raster.Pixels.Slice(offset, rowBytes);
            offset += raster.Stride;
            var target = samples[(y * JpegDiscreteCosineTransformOrder.Side)..];
            if (vector)
            {
                ReadVector(source, target, raster.Layout);
            }
            else
            {
                ReadScalar(source, target, width, raster.Layout);
            }
        }

        if (rows < JpegDiscreteCosineTransformOrder.Side)
        {
            JpegEncoderEdges.RepeatLastRow(samples[..(ChromaRedOffset + JpegDiscreteCosineTransformOrder.Coefficients)], rows);
        }
    }

    /// <summary>Converts a full row from packed pixels without copying into an intermediate row.</summary>
    /// <param name="source">The eight packed pixels.</param>
    /// <param name="target">The row position in the first plane, followed by the other planes.</param>
    /// <param name="layout">The packing and alpha treatment of the input.</param>
    private static void ReadVector(ReadOnlySpan<byte> source, Span<float> target, JpegEncoderLayout layout)
    {
        if (Avx2.IsSupported)
        {
            ReadWide(source, target, layout);
            return;
        }

        Vector128<byte> first;
        Vector128<byte> last;
        if (layout.BytesPerPixel == JpegEncoderLayout.RedGreenBlue24Bytes)
        {
            RedGreenBlue24Vectors.ExpandEight(source, out first, out last);
        }
        else
        {
            ref var start = ref MemoryMarshal.GetReference(source);
            first = Vector128.LoadUnsafe(ref start);
            last = Vector128.LoadUnsafe(ref start, (nuint)Vector128<byte>.Count);
            if (layout.WhiteMatte)
            {
                first = JpegBlueGreenRedAlphaMatte.Composite(first);
                last = JpegBlueGreenRedAlphaMatte.Composite(last);
            }
        }

        StoreVector(first.AsUInt32(), target);
        StoreVector(last.AsUInt32(), target[Vector128<uint>.Count..]);
    }

    /// <summary>Converts eight packed pixels into one vector per colour component on AVX2.</summary>
    /// <param name="source">The eight packed pixels.</param>
    /// <param name="target">The row position in the first plane, followed by the other planes.</param>
    /// <param name="layout">The packing and alpha treatment of the input.</param>
    private static void ReadWide(ReadOnlySpan<byte> source, Span<float> target, JpegEncoderLayout layout)
    {
        Vector256<byte> redGreenBlue;
        if (layout.BytesPerPixel == JpegEncoderLayout.RedGreenBlue24Bytes)
        {
            RedGreenBlue24Vectors.ExpandEight(source, out var first, out var last);
            redGreenBlue = Vector256.Create(first, last);
        }
        else
        {
            redGreenBlue = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(source));
            if (layout.WhiteMatte)
            {
                redGreenBlue = JpegBlueGreenRedAlphaMatte.CompositeWide(redGreenBlue);
            }
        }

        var packed = redGreenBlue.AsUInt32();
        var mask = Vector256.Create((uint)byte.MaxValue);
        var red = (packed & mask).AsInt32();
        var green = ((packed >> GreenShift) & mask).AsInt32();
        var blue = ((packed >> BlueShift) & mask).AsInt32();
        ConvertWide(red, green, blue, Luma).StoreUnsafe(ref MemoryMarshal.GetReference(target));
        ConvertWide(red, green, blue, ChromaBlue).StoreUnsafe(ref MemoryMarshal.GetReference(target[ChromaBlueOffset..]));
        ConvertWide(red, green, blue, ChromaRed).StoreUnsafe(ref MemoryMarshal.GetReference(target[ChromaRedOffset..]));
    }

    /// <summary>Converts one row, repeating the last pixel if the source row is short.</summary>
    /// <param name="source">The packed row, with at least one pixel.</param>
    /// <param name="target">The row position in the first plane, followed by the other planes.</param>
    /// <param name="width">The number of pixels in the source row.</param>
    /// <param name="layout">The packing and alpha treatment of the input.</param>
    private static void ReadScalar(ReadOnlySpan<byte> source, Span<float> target, int width, JpegEncoderLayout layout)
    {
        var redOffset = layout.WhiteMatte ? BlueChannel : 0;
        var blueOffset = BlueChannel - redOffset;
        for (var x = 0; x < width; x++)
        {
            var offset = x * layout.BytesPerPixel;
            int red = source[offset + redOffset];
            int green = source[offset + 1];
            int blue = source[offset + blueOffset];
            if (layout.WhiteMatte)
            {
                var alpha = source[offset + JpegBlueGreenRedAlphaMatte.AlphaIndex];
                red = JpegBlueGreenRedAlphaMatte.Composite(red, alpha);
                green = JpegBlueGreenRedAlphaMatte.Composite(green, alpha);
                blue = JpegBlueGreenRedAlphaMatte.Composite(blue, alpha);
            }

            target[x] = ConvertScalar(red, green, blue, Luma);
            target[ChromaBlueOffset + x] = ConvertScalar(red, green, blue, ChromaBlue);
            target[ChromaRedOffset + x] = ConvertScalar(red, green, blue, ChromaRed);
        }

        var missing = JpegDiscreteCosineTransformOrder.Side - width;
        if (missing == 0)
        {
            return;
        }

        target.Slice(width, missing).Fill(target[width - 1]);
        target.Slice(ChromaBlueOffset + width, missing).Fill(target[ChromaBlueOffset + width - 1]);
        target.Slice(ChromaRedOffset + width, missing).Fill(target[ChromaRedOffset + width - 1]);
    }

    /// <summary>Deinterleaves four pixels and computes all three component values in parallel.</summary>
    /// <param name="packed">Four pixels as little-endian RGBA words.</param>
    /// <param name="target">The start of four columns in the first component plane.</param>
    private static void StoreVector(Vector128<uint> packed, Span<float> target)
    {
        var mask = Vector128.Create((uint)byte.MaxValue);
        var red = (packed & mask).AsInt32();
        var green = ((packed >> GreenShift) & mask).AsInt32();
        var blue = ((packed >> BlueShift) & mask).AsInt32();
        Vector128.ConvertToSingle(ConvertVector(red, green, blue, Luma)).StoreUnsafe(ref MemoryMarshal.GetReference(target));
        Vector128.ConvertToSingle(ConvertVector(red, green, blue, ChromaBlue)).StoreUnsafe(ref MemoryMarshal.GetReference(target[ChromaBlueOffset..]));
        Vector128.ConvertToSingle(ConvertVector(red, green, blue, ChromaRed)).StoreUnsafe(ref MemoryMarshal.GetReference(target[ChromaRedOffset..]));
    }

    /// <summary>Applies the fixed-point colour row to one pixel.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <param name="weights">The selected component's conversion row.</param>
    /// <returns>The centered eight-bit sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ConvertScalar(int red, int green, int blue, JpegEncoderWeights weights)
    {
        var sum = (red * weights.Red) + (green * weights.Green) + (blue * weights.Blue) + Round;
        return Math.Min((sum >> WeightBits) + weights.Offset, Upper);
    }

    /// <summary>Applies the same fixed-point colour row to four pixels.</summary>
    /// <param name="red">Four red channels.</param>
    /// <param name="green">Four green channels.</param>
    /// <param name="blue">Four blue channels.</param>
    /// <param name="weights">The selected component's conversion row.</param>
    /// <returns>Four centered eight-bit samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> ConvertVector(Vector128<int> red, Vector128<int> green, Vector128<int> blue, JpegEncoderWeights weights)
    {
        var sum = (red * Vector128.Create(weights.Red)) + (green * Vector128.Create(weights.Green))
            + (blue * Vector128.Create(weights.Blue)) + Vector128.Create(Round);
        return Vector128.Min((sum >> WeightBits) + Vector128.Create(weights.Offset), Vector128.Create(Upper));
    }

    /// <summary>Applies the fixed-point colour row to eight pixels and converts the results for the discrete cosine transform.</summary>
    /// <param name="red">Eight red channels.</param>
    /// <param name="green">Eight green channels.</param>
    /// <param name="blue">Eight blue channels.</param>
    /// <param name="weights">The selected component's conversion row.</param>
    /// <returns>Eight centered samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> ConvertWide(Vector256<int> red, Vector256<int> green, Vector256<int> blue, JpegEncoderWeights weights)
    {
        var sum = (red * Vector256.Create(weights.Red)) + (green * Vector256.Create(weights.Green))
            + (blue * Vector256.Create(weights.Blue)) + Vector256.Create(Round);
        var centered = (sum >> WeightBits) + Vector256.Create(weights.Offset);
        return Vector256.ConvertToSingle(Vector256.Min(centered, Vector256.Create(Upper)));
    }
}
