// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Applies T.81 H.1.2.1 gradient prediction in scan order without copying the input rows.</summary>
internal static class JpegLosslessEncoderRows
{
    /// <summary>One portable 128-bit vector's byte count.</summary>
    private const int VectorBytes = 16;

    /// <summary>The number of unsigned sample values in one widened vector.</summary>
    private const int SampleLanes = VectorBytes / sizeof(ushort);

    /// <summary>Writes RGB residuals from one packed RGBA row, discarding the input alpha channel.</summary>
    /// <param name="writer">The scan's entropy writer.</param>
    /// <param name="row">The current row, including alpha bytes.</param>
    /// <param name="above">The previous row, or empty for the first row.</param>
    /// <param name="initial">The first-sample predictor.</param>
    internal static void WriteRedGreenBlue(
        scoped ref JpegEntropyWriter<IBufferWriter<byte>> writer,
        scoped ReadOnlySpan<byte> row,
        scoped ReadOnlySpan<byte> above,
        int initial)
    {
        for (var channel = 0; channel < JpegLosslessEncoding.RedGreenBlueComponents; channel++)
        {
            var prediction = above.IsEmpty ? initial : above[channel];
            JpegLosslessEncoderDifferences.Write(ref writer, (short)(row[channel] - prediction));
        }

        var offset = Vector128.IsHardwareAccelerated
            ? WriteRedGreenBlueVectors(ref writer, row, above)
            : ImageSize.PixelBytes;
        for (; offset < row.Length; offset += ImageSize.PixelBytes)
        {
            for (var channel = 0; channel < JpegLosslessEncoding.RedGreenBlueComponents; channel++)
            {
                var sample = offset + channel;
                var difference = row[sample] - row[sample - ImageSize.PixelBytes];
                if (!above.IsEmpty)
                {
                    difference += above[sample - ImageSize.PixelBytes] - above[sample];
                }

                JpegLosslessEncoderDifferences.Write(ref writer, (short)difference);
            }
        }
    }

    /// <summary>Writes a row of raw interleaved component samples.</summary>
    /// <param name="writer">The scan's entropy writer.</param>
    /// <param name="row">The current full-resolution sample row.</param>
    /// <param name="above">The previous sample row, or empty for the first row.</param>
    /// <param name="initial">The first-sample predictor.</param>
    /// <param name="components">The number of samples in one pixel.</param>
    internal static void WriteRaw(
        scoped ref JpegEntropyWriter<IBufferWriter<byte>> writer,
        scoped ReadOnlySpan<ushort> row,
        scoped ReadOnlySpan<ushort> above,
        int initial,
        int components)
    {
        for (var channel = 0; channel < components; channel++)
        {
            var prediction = above.IsEmpty ? initial : above[channel];
            JpegLosslessEncoderDifferences.Write(ref writer, unchecked((short)(row[channel] - prediction)));
        }

        var index = Vector128.IsHardwareAccelerated
            ? WriteRawVectors(ref writer, row, above, components)
            : components;
        for (; index < row.Length; index++)
        {
            var difference = row[index] - row[index - components];
            if (!above.IsEmpty)
            {
                difference += above[index - components] - above[index];
            }

            JpegLosslessEncoderDifferences.Write(ref writer, unchecked((short)difference));
        }
    }

    /// <summary>Widens RGBA bytes, then calculates residuals before serial entropy coding.</summary>
    /// <param name="writer">The scan's entropy writer.</param>
    /// <param name="row">The current RGBA row.</param>
    /// <param name="above">The previous RGBA row, or empty for the first row.</param>
    /// <returns>The first unread pixel byte offset.</returns>
    private static int WriteRedGreenBlueVectors(
        scoped ref JpegEntropyWriter<IBufferWriter<byte>> writer,
        scoped ReadOnlySpan<byte> row,
        scoped ReadOnlySpan<byte> above)
    {
        Span<short> residuals = stackalloc short[VectorBytes];
        var offset = ImageSize.PixelBytes;
        for (; offset <= row.Length - VectorBytes; offset += VectorBytes)
        {
            var current = Load(row, offset);
            var left = Load(row, offset - ImageSize.PixelBytes);
            var low = Vector128.WidenLower(current) - Vector128.WidenLower(left);
            var high = Vector128.WidenUpper(current) - Vector128.WidenUpper(left);
            if (!above.IsEmpty)
            {
                var upperLeft = Load(above, offset - ImageSize.PixelBytes);
                var upper = Load(above, offset);
                low += Vector128.WidenLower(upperLeft) - Vector128.WidenLower(upper);
                high += Vector128.WidenUpper(upperLeft) - Vector128.WidenUpper(upper);
            }

            ref var workspace = ref MemoryMarshal.GetReference(residuals);
            low.AsInt16().StoreUnsafe(ref workspace);
            high.AsInt16().StoreUnsafe(ref workspace, (nuint)SampleLanes);
            WriteRedGreenBlueResiduals(ref writer, residuals);
        }

        return offset;
    }

    /// <summary>Writes RGB values from a residual vector while omitting its alpha lanes.</summary>
    /// <param name="writer">The scan's entropy writer.</param>
    /// <param name="residuals">The differences in RGBA order.</param>
    private static void WriteRedGreenBlueResiduals(scoped ref JpegEntropyWriter<IBufferWriter<byte>> writer, scoped ReadOnlySpan<short> residuals)
    {
        for (var offset = 0; offset < residuals.Length; offset += ImageSize.PixelBytes)
        {
            for (var channel = 0; channel < JpegLosslessEncoding.RedGreenBlueComponents; channel++)
            {
                JpegLosslessEncoderDifferences.Write(ref writer, residuals[offset + channel]);
            }
        }
    }

    /// <summary>Uses unsigned lanes so addition and subtraction give exact modulo-65536 residuals.</summary>
    /// <param name="writer">The scan's entropy writer.</param>
    /// <param name="row">The current row in component order.</param>
    /// <param name="above">The previous row, or empty for the first row.</param>
    /// <param name="components">The samples per pixel.</param>
    /// <returns>The first unread sample index.</returns>
    private static int WriteRawVectors(
        scoped ref JpegEntropyWriter<IBufferWriter<byte>> writer,
        scoped ReadOnlySpan<ushort> row,
        scoped ReadOnlySpan<ushort> above,
        int components)
    {
        Span<short> residuals = stackalloc short[SampleLanes];
        var index = components;
        for (; index <= row.Length - SampleLanes; index += SampleLanes)
        {
            var differences = Load(row, index) - Load(row, index - components);
            if (!above.IsEmpty)
            {
                differences += Load(above, index - components) - Load(above, index);
            }

            differences.AsInt16().StoreUnsafe(ref MemoryMarshal.GetReference(residuals));
            foreach (var difference in residuals)
            {
                JpegLosslessEncoderDifferences.Write(ref writer, difference);
            }
        }

        return index;
    }

    /// <summary>Loads the vector at a row position whose remaining length was checked by the loop.</summary>
    /// <typeparam name="T">The byte or 16-bit component storage type.</typeparam>
    /// <param name="row">The complete sample row.</param>
    /// <param name="offset">The first sample in the vector.</param>
    /// <returns>The contiguous sample vector.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<T> Load<T>(ReadOnlySpan<T> row, int offset)
        where T : unmanaged =>
        Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(row), (nuint)offset);
}
