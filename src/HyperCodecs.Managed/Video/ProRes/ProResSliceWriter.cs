// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.ProRes;

/// <summary>Writes the three component streams of a progressive slice in SMPTE RDD 36 §5.3 order.</summary>
internal static class ProResSliceWriter
{
    /// <summary>Maximum coded slice size for all supported ten-bit inputs, before writing any lengths.</summary>
    internal const int MaximumSliceBytes = SliceHeaderBytes + (MaximumColorBlocks * JpegDiscreteCosineTransformOrder.Coefficients * MaximumBytesPerCoefficient);

    /// <summary>The slice header size without alpha.</summary>
    private const int SliceHeaderBytes = 6;

    /// <summary>The first two-byte component length is after the size and quantization bytes.</summary>
    private const int LumaSizeOffset = 2;

    /// <summary>The second two-byte component length follows the luma length.</summary>
    private const int ChromaBlueSizeOffset = LumaSizeOffset + sizeof(ushort);

    /// <summary>The number of horizontal luma blocks in a macroblock.</summary>
    private const int LumaColumns = 2;

    /// <summary>The number of vertical blocks in a macroblock.</summary>
    private const int BlockRows = 2;

    /// <summary>The most luma blocks in a slice.</summary>
    private const int MaximumLumaBlocks = ProResPictureLayout.DesiredSliceWidth * LumaColumns * BlockRows;

    /// <summary>The most colour blocks in a 4:2:2 slice, including both chroma components.</summary>
    private const int MaximumColorBlocks = MaximumLumaBlocks * 2;

    /// <summary>Conservative bound for one DC value or one AC run, level and sign, including padding.</summary>
    private const int MaximumBytesPerCoefficient = 8;

    /// <summary>The last index using the low range of the quantization scale from SMPTE RDD 36 §7.3.</summary>
    private const int LowQuantizationLimit = 128;

    /// <summary>The scale increment per index in the upper quantization range.</summary>
    private const int HighScaleStep = 4;

    /// <summary>Transforms and writes a slice using default constant weight matrices.</summary>
    /// <param name="image">The planar source frame.</param>
    /// <param name="slice">The slice position and width in macroblocks.</param>
    /// <param name="quantizationIndex">The scale selector for all three components.</param>
    /// <param name="destination">Room for the maximum coded slice length.</param>
    /// <returns>The exact coded slice length in bytes.</returns>
    internal static int Write(ProResPlanes image, ProResSlice slice, int quantizationIndex, Span<byte> destination)
    {
        var scale = quantizationIndex <= LowQuantizationLimit
            ? quantizationIndex
            : LowQuantizationLimit + ((quantizationIndex - LowQuantizationLimit) * HighScaleStep);

        // Invert §7.3 and §7.5.1: ten-bit source samples double the reconstructed amplitude,
        // and the constant default quantization weight of four cancels the remaining factor.
        Span<float> factors = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        factors.Fill(1F / scale);
        Span<int> scanned = stackalloc int[MaximumLumaBlocks * JpegDiscreteCosineTransformOrder.Coefficients];
        var start = SliceHeaderBytes;
        var lumaLength = WriteComponent(image.Luma, slice, LumaColumns, factors, scanned, destination[start..]);
        start += lumaLength;
        var blueLength = WriteComponent(image.ChromaBlue, slice, 1, factors, scanned, destination[start..]);
        start += blueLength;
        var redLength = WriteComponent(image.ChromaRed, slice, 1, factors, scanned, destination[start..]);

        destination[0] = SliceHeaderBytes << ProResFrameHeaders.HeaderSizeShift;
        destination[1] = (byte)quantizationIndex;
        BinaryPrimitives.WriteUInt16BigEndian(destination[LumaSizeOffset..], (ushort)lumaLength);
        BinaryPrimitives.WriteUInt16BigEndian(destination[ChromaBlueSizeOffset..], (ushort)blueLength);
        return start + redLength;
    }

    /// <summary>Writes the independent coefficient stream for one colour component.</summary>
    /// <param name="plane">The source plane.</param>
    /// <param name="slice">The position in the macroblock grid.</param>
    /// <param name="blockColumns">The number of component block columns per macroblock.</param>
    /// <param name="factors">The reciprocal quantization step for each coefficient.</param>
    /// <param name="scanned">Reusable staging for all coefficients in the slice component.</param>
    /// <param name="destination">Space for the coded component.</param>
    /// <returns>The number of bytes in this component stream.</returns>
    private static int WriteComponent(
        ProResPlane plane,
        ProResSlice slice,
        int blockColumns,
        ReadOnlySpan<float> factors,
        Span<int> scanned,
        Span<byte> destination)
    {
        var blocks = slice.Macroblocks * blockColumns * BlockRows;
        scanned = scanned[..(blocks * JpegDiscreteCosineTransformOrder.Coefficients)];
        ProResBlockTransform.TransformSlice(plane, slice, blockColumns, factors, scanned);
        return ProResCoefficientWriter.Write(scanned, blocks, destination);
    }
}
