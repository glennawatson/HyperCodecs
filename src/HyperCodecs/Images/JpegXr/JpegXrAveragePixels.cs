// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Reconstructs an opaque image from DC-only luma and optional 4:4:4 chroma.</summary>
internal static class JpegXrAveragePixels
{
    /// <summary>The width and height of a complete macroblock.</summary>
    private const int Edge = JpegXrWindow.MacroblockEdge;

    /// <summary>The edge length of one inverse transform block in pixels.</summary>
    private const int BlockEdge = 4;

    /// <summary>The boundary between halves of the inverse transform block.</summary>
    private const int HalfBlockEdge = 2;

    /// <summary>The divisor shift for an 8-bit sample in a scaled plane.</summary>
    private const int ScaledShift = 3;

    /// <summary>The reconstruction rounding bias applied before scaled output reduction.</summary>
    private const int ScaledRounding = 3;

    /// <summary>The midpoint restored to each unsigned 8-bit output sample.</summary>
    private const int SampleBias = 128;

    /// <summary>The green channel offset in a little-endian packed pixel.</summary>
    private const int GreenShift = 8;

    /// <summary>The blue channel offset in a little-endian packed pixel.</summary>
    private const int BlueShift = 16;

    /// <summary>The alpha mask for fully opaque pixels.</summary>
    private const int Opaque = unchecked((int)0xFF000000);

    /// <summary>The mask selecting the pixel's coordinate within an inverse transform block.</summary>
    private const int PhaseMask = BlockEdge - 1;

    /// <summary>Writes one macroblock clipped to the displayed image's boundaries.</summary>
    /// <param name="destination">All packed pixels in display order.</param>
    /// <param name="bounds">The macroblock's location relative to the stored image.</param>
    /// <param name="coefficients">The quantized average values recovered for the macroblock.</param>
    /// <param name="quantizers">The quantizer of each component.</param>
    /// <param name="scaled">Whether to apply the scaled color formatting path.</param>
    internal static void Write(
        Span<uint> destination,
        JpegXrAveragePixelsMacroblock bounds,
        JpegXrCoefficients coefficients,
        JpegXrCoefficients quantizers,
        bool scaled)
    {
        var left = Math.Max(0, -bounds.X);
        var top = Math.Max(0, -bounds.Y);
        var right = Math.Min(Edge, bounds.Size.Width - bounds.X);
        var bottom = Math.Min(Edge, bounds.Size.Height - bounds.Y);
        if (left >= right || top >= bottom)
        {
            return;
        }

        var region = new Region(left, top, right, bottom);
        var constantCoefficients = ScaleCoefficients(coefficients, quantizers);
        if (((constantCoefficients.Y | constantCoefficients.U | constantCoefficients.V) & (Edge - 1)) == 0)
        {
            WriteFlat(destination, bounds, region, Pack(Sample(constantCoefficients, 0, 0, scaled), scaled));
            return;
        }

        WriteSamples(destination, bounds, region, constantCoefficients, scaled);
    }

    /// <summary>Returns the raster size after JPEG XR's display rotation.</summary>
    /// <param name="size">The stored raster size.</param>
    /// <param name="orientation">The display transform.</param>
    /// <returns>The size after any axis swap.</returns>
    internal static ImageSize Orient(ImageSize size, JpegXrOrientation orientation) =>
        IsRotated(orientation) ? new ImageSize(size.Height, size.Width) : size;

    /// <summary>Fills one displayed rectangle when all its pixels are equal.</summary>
    /// <param name="destination">The displayed raster.</param>
    /// <param name="bounds">The block's origin and display transform.</param>
    /// <param name="region">The visible portion before orientation.</param>
    /// <param name="value">The common packed pixel.</param>
    private static void WriteFlat(Span<uint> destination, JpegXrAveragePixelsMacroblock bounds, Region region, uint value)
    {
        var topLeft = GetIndex(bounds, region.Left, region.Top);
        var topRight = GetIndex(bounds, region.Right - 1, region.Top);
        var bottomLeft = GetIndex(bounds, region.Left, region.Bottom - 1);
        var bottomRight = GetIndex(bounds, region.Right - 1, region.Bottom - 1);
        var stride = Orient(bounds.Size, bounds.Orientation).Width;
        var width = IsRotated(bounds.Orientation) ? region.Bottom - region.Top : region.Right - region.Left;
        var first = Math.Min(Math.Min(topLeft, topRight), Math.Min(bottomLeft, bottomRight));
        var last = Math.Max(Math.Max(topLeft, topRight), Math.Max(bottomLeft, bottomRight));
        for (var offset = first; offset <= last; offset += stride)
        {
            destination.Slice(offset, width).Fill(value);
        }
    }

    /// <summary>Reconstructs a visible region whose pixels can differ because of inverse transform rounding.</summary>
    /// <param name="destination">The displayed raster.</param>
    /// <param name="bounds">The block's origin and display transform.</param>
    /// <param name="region">The visible portion before orientation.</param>
    /// <param name="constantCoefficients">The dequantized coefficients.</param>
    /// <param name="scaled">Whether to undo scaled color formatting.</param>
    private static void WriteSamples(Span<uint> destination, JpegXrAveragePixelsMacroblock bounds, Region region, JpegXrCoefficients constantCoefficients, bool scaled)
    {
        if (CanWriteVectors(bounds, region))
        {
            WriteVectors(destination, bounds, region, constantCoefficients, scaled);
            return;
        }

        for (var y = region.Top; y < region.Bottom; y++)
        {
            for (var x = region.Left; x < region.Right; x++)
            {
                destination[GetIndex(bounds, x, y)] = Pack(Sample(constantCoefficients, x, y, scaled), scaled);
            }
        }
    }

    /// <summary>Checks whether whole transform rows map to contiguous native-endian output.</summary>
    /// <param name="bounds">The block's origin and display transform.</param>
    /// <param name="region">The visible portion before orientation.</param>
    /// <returns>Whether the vector writer can copy directly to the destination.</returns>
    private static bool CanWriteVectors(JpegXrAveragePixelsMacroblock bounds, Region region) =>
        Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian
        && bounds.Orientation == JpegXrOrientation.Identity && ((region.Left | region.Right) & PhaseMask) == 0;

    /// <summary>Decodes complete four-pixel blocks into contiguous destination rows.</summary>
    /// <param name="destination">The displayed raster.</param>
    /// <param name="bounds">The block's unrotated origin.</param>
    /// <param name="region">The visible portion aligned to four-pixel columns.</param>
    /// <param name="constantCoefficients">The dequantized coefficients.</param>
    /// <param name="scaled">Whether to undo scaled color formatting.</param>
    private static void WriteVectors(Span<uint> destination, JpegXrAveragePixelsMacroblock bounds, Region region, JpegXrCoefficients constantCoefficients, bool scaled)
    {
        for (var y = region.Top; y < region.Bottom; y++)
        {
            var blockY = y / BlockEdge;
            var phase = y & PhaseMask;
            for (var x = region.Left; x < region.Right; x += BlockEdge)
            {
                var block = LiftBlock(constantCoefficients, x / BlockEdge, blockY, scaled);
                var packed = PackFour(LiftRow(block.Y, phase), LiftRow(block.U, phase), LiftRow(block.V, phase), scaled);
                packed.CopyTo(destination[GetIndex(bounds, x, y)..]);
            }
        }
    }

    /// <summary>Maps a local macroblock coordinate to the displayed pixel order.</summary>
    /// <param name="bounds">The block's origin and display transform.</param>
    /// <param name="x">The local column of the pixel.</param>
    /// <param name="y">The local row of the pixel.</param>
    /// <returns>The pixel index in the packed output.</returns>
    private static int GetIndex(JpegXrAveragePixelsMacroblock bounds, int x, int y)
    {
        x += bounds.X;
        y += bounds.Y;
        var (width, height) = bounds.Size;
        return bounds.Orientation switch
        {
            JpegXrOrientation.FlipVertical => ((height - 1 - y) * width) + x,
            JpegXrOrientation.FlipHorizontal => (y * width) + width - 1 - x,
            JpegXrOrientation.FlipBoth => ((height - y) * width) - 1 - x,
            JpegXrOrientation.Rotate => (x * height) + height - 1 - y,
            JpegXrOrientation.RotateVertical => ((width - x) * height) - 1 - y,
            JpegXrOrientation.RotateHorizontal => (x * height) + y,
            JpegXrOrientation.RotateBoth => ((width - 1 - x) * height) + y,
            _ => (y * width) + x,
        };
    }

    /// <summary>Applies the per-channel dequantization factors with checked narrowing.</summary>
    /// <param name="values">The recovered quantized average coefficients.</param>
    /// <param name="quantizers">The multipliers for the three channels.</param>
    /// <returns>The dequantized coefficients for the inverse transform.</returns>
    private static JpegXrCoefficients ScaleCoefficients(JpegXrCoefficients values, JpegXrCoefficients quantizers) =>
        new(
            JpegXrCoefficients.CheckRange((long)values.Y * quantizers.Y),
            JpegXrCoefficients.CheckRange((long)values.U * quantizers.U),
            JpegXrCoefficients.CheckRange((long)values.V * quantizers.V));

    /// <summary>Runs the two inverse transform stages for one visible pixel.</summary>
    /// <param name="coefficients">The dequantized macroblock coefficients.</param>
    /// <param name="x">The local column of the pixel.</param>
    /// <param name="y">The local row of the pixel.</param>
    /// <param name="scaled">Whether the first transform scales chroma.</param>
    /// <returns>The reconstructed signed luma and chroma samples.</returns>
    private static JpegXrCoefficients Sample(JpegXrCoefficients coefficients, int x, int y, bool scaled)
    {
        var block = LiftBlock(coefficients, x / BlockEdge, y / BlockEdge, scaled);
        var phaseX = x & PhaseMask;
        var phaseY = y & PhaseMask;
        return new(Lift(block.Y, phaseX, phaseY), Lift(block.U, phaseX, phaseY), Lift(block.V, phaseX, phaseY));
    }

    /// <summary>Recovers the average coefficients that feed one second-stage transform block.</summary>
    /// <param name="coefficients">The dequantized macroblock coefficients.</param>
    /// <param name="blockX">The block's column within the macroblock.</param>
    /// <param name="blockY">The block's row within the macroblock.</param>
    /// <param name="scaled">Whether the first transform scales chroma.</param>
    /// <returns>The average values for the selected block.</returns>
    private static JpegXrCoefficients LiftBlock(JpegXrCoefficients coefficients, int blockX, int blockY, bool scaled)
    {
        var chromaShift = scaled ? 1 : 0;
        return new(
            Lift(coefficients.Y, blockX, blockY),
            Lift(coefficients.U, blockX, blockY) << chromaShift,
            Lift(coefficients.V, blockX, blockY) << chromaShift);
    }

    /// <summary>Evaluates one four-pixel row of the DC-only inverse transform.</summary>
    /// <param name="constantCoefficient">The coefficient in the first transform slot.</param>
    /// <param name="y">The local transform row.</param>
    /// <returns>Four signed samples in ascending column order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> LiftRow(int constantCoefficient, int y) =>
        Vector128.Create(Lift(constantCoefficient, 0, y), Lift(constantCoefficient, 1, y), Lift(constantCoefficient, HalfBlockEdge, y), Lift(constantCoefficient, PhaseMask, y));

    /// <summary>Evaluates one position of the inverse transform when only the first coefficient is nonzero.</summary>
    /// <param name="constantCoefficient">The coefficient in the first transform slot.</param>
    /// <param name="x">The local transform column.</param>
    /// <param name="y">The local transform row.</param>
    /// <returns>The signed transform result for that position.</returns>
    private static int Lift(int constantCoefficient, int x, int y)
    {
        // T.832's 4x4 inverse transform with only its first input nonzero. The rounding
        // in each lifting stage can produce different pixels even without detail coefficients.
        var high = (int)(((long)constantCoefficient + 1) >> 1);
        var corner = (x is 0 or PhaseMask) && (y is 0 or PhaseMask);
        var half = corner ? constantCoefficient - high : high;
        return (half >> 1) + ((x < HalfBlockEdge && y < HalfBlockEdge) ? half & 1 : 0);
    }

    /// <summary>Converts signed luma and chroma to one opaque native-endian RGBA word.</summary>
    /// <param name="pixel">The reconstructed signed components.</param>
    /// <param name="scaled">Whether to undo scaled color formatting.</param>
    /// <returns>The pixel with red at the lowest memory address.</returns>
    private static uint Pack(JpegXrCoefficients pixel, bool scaled)
    {
        var (y, firstChroma, secondChroma) = pixel;
        var green = y - (-firstChroma >> 1);
        var red = green - firstChroma - ((secondChroma + 1) >> 1);
        var blue = secondChroma + red;
        var packed = (uint)(ToByte(red, scaled) | (ToByte(green, scaled) << GreenShift) | (ToByte(blue, scaled) << BlueShift) | Opaque);

        // Reading the value's memory as little-endian swaps the bytes on a big-endian host, so red stays at the lowest address.
        return BinaryPrimitives.ReadUInt32LittleEndian(MemoryMarshal.AsBytes(new ReadOnlySpan<uint>(in packed)));
    }

    /// <summary>Converts four signed sample groups to opaque little-endian RGBA words.</summary>
    /// <param name="y">The four consecutive luma values.</param>
    /// <param name="firstChroma">The first chroma value at each lane.</param>
    /// <param name="secondChroma">The second chroma value at each lane.</param>
    /// <param name="scaled">Whether to undo scaled color formatting.</param>
    /// <returns>The four packed pixels in ascending column order.</returns>
    private static Vector128<uint> PackFour(Vector128<int> y, Vector128<int> firstChroma, Vector128<int> secondChroma, bool scaled)
    {
        var green = y - (-firstChroma >> 1);
        var red = green - firstChroma - ((secondChroma + Vector128<int>.One) >> 1);
        var blue = secondChroma + red;
        return (ToBytes(red, scaled) | (ToBytes(green, scaled) << GreenShift)
            | (ToBytes(blue, scaled) << BlueShift) | Vector128.Create(Opaque)).AsUInt32();
    }

    /// <summary>Converts one signed channel to the unsigned byte range.</summary>
    /// <param name="sample">The signed reconstructed value.</param>
    /// <param name="scaled">Whether to undo scaled color formatting before clipping.</param>
    /// <returns>The channel value in the range from 0 to 255.</returns>
    private static int ToByte(int sample, bool scaled)
    {
        var value = (scaled ? (sample + ScaledRounding) >> ScaledShift : sample) + SampleBias;
        return Math.Clamp(value, 0, byte.MaxValue);
    }

    /// <summary>Converts four signed channels to the unsigned byte range.</summary>
    /// <param name="samples">The four signed reconstructed values.</param>
    /// <param name="scaled">Whether to undo scaled color formatting before clipping.</param>
    /// <returns>Four channels in the byte range, each still stored in a 32-bit lane.</returns>
    private static Vector128<int> ToBytes(Vector128<int> samples, bool scaled)
    {
        var values = scaled ? (samples + Vector128.Create(ScaledRounding)) >> ScaledShift : samples;
        values += Vector128.Create(SampleBias);
        return Vector128.Min(Vector128.Max(values, Vector128<int>.Zero), Vector128.Create((int)byte.MaxValue));
    }

    /// <summary>Checks whether the display transform exchanges the stored raster axes.</summary>
    /// <param name="orientation">The display transform.</param>
    /// <returns>Whether display dimensions exchange width and height.</returns>
    private static bool IsRotated(JpegXrOrientation orientation) => orientation >= JpegXrOrientation.Rotate;

    /// <summary>The visible limits in one macroblock's local coordinates.</summary>
    /// <param name="Left">The first included column.</param>
    /// <param name="Top">The first included row.</param>
    /// <param name="Right">The first excluded column.</param>
    /// <param name="Bottom">The first excluded row.</param>
    private readonly record struct Region(int Left, int Top, int Right, int Bottom);
}
