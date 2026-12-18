// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Forms an H.263 motion vector and copies its prediction from the previous picture.</summary>
internal static class H263Motion
{
    /// <summary>The chroma width and height of a macroblock.</summary>
    private const int ChromaSide = H263Format.MacroblockSide >> 1;

    /// <summary>Reads a vector using the median of the three candidates in H.263 Figure 12.</summary>
    /// <param name="bits">The reader at the vector differences.</param>
    /// <param name="above">The preceding row's vectors, updated from left to right.</param>
    /// <param name="left">The vector of the macroblock to the left, or zero at the edge.</param>
    /// <param name="resetAbove">Whether the picture or an explicit group begins at this row.</param>
    /// <param name="column">The column of the current macroblock.</param>
    /// <param name="motion">The picture's motion vector rules.</param>
    /// <returns>The wrapped motion vector.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static H263MotionVector ReadVector(
        scoped ref MostSignificantBitReader bits,
        scoped ReadOnlySpan<H263MotionVector> above,
        H263MotionVector left,
        bool resetAbove,
        int column,
        H263PictureMotion motion) => ReadVector(ref bits, MedianPredictor(above, left, resetAbove, column), motion);

    /// <summary>Reads the motion vector differences from an already calculated predictor.</summary>
    /// <param name="bits">The reader at the vector differences.</param>
    /// <param name="predictor">The vector predicted from the available neighbours.</param>
    /// <param name="motion">The picture's motion vector rules.</param>
    /// <returns>The wrapped motion vector.</returns>
    internal static H263MotionVector ReadVector(scoped ref MostSignificantBitReader bits, H263MotionVector predictor, H263PictureMotion motion)
    {
        if (motion.UsesExtendedVectors)
        {
            return H263ExtendedMotionCodes.Read(ref bits, predictor);
        }

        var horizontal = ReadDifference(ref bits) + predictor.X;
        var vertical = ReadDifference(ref bits) + predictor.Y;
        return new(
            H263MotionRange.Wrap(horizontal, H263MotionRange.Minimum(predictor.X, motion.Mode)),
            H263MotionRange.Wrap(vertical, H263MotionRange.Minimum(predictor.Y, motion.Mode)));
    }

    /// <summary>Writes the two wrapped differences from the median predictor.</summary>
    /// <param name="writer">The output at the vector field.</param>
    /// <param name="vector">The absolute vector in half-luma-pixel units.</param>
    /// <param name="predictor">The vector predicted from the preceding macroblocks.</param>
    internal static void WriteVector(scoped ref MostSignificantBitWriter writer, H263MotionVector vector, H263MotionVector predictor)
    {
        const int Bias = H263MotionRange.DifferenceBias;
        var horizontal = H263MotionRange.Wrap(vector.X - predictor.X, -Bias) + Bias;
        var vertical = H263MotionRange.Wrap(vector.Y - predictor.Y, -Bias) + Bias;
        var words = H263PictureCodes.MotionDifferenceCodes;
        var lengths = H263PictureCodes.MotionDifferenceLengths;
        writer.Write(words[horizontal], lengths[horizontal]);
        writer.Write(words[vertical], lengths[vertical]);
    }

    /// <summary>Finds the median prediction from the available neighbours (H.263 Figure 12).</summary>
    /// <param name="above">The preceding row's vectors, updated from left to right.</param>
    /// <param name="left">The vector of the macroblock to the left, or zero at the edge.</param>
    /// <param name="resetAbove">Whether the picture or an explicit group begins at this row.</param>
    /// <param name="column">The column of the current macroblock.</param>
    /// <returns>The prediction in half-luma-pixel units.</returns>
    internal static H263MotionVector MedianPredictor(scoped ReadOnlySpan<H263MotionVector> above, H263MotionVector left, bool resetAbove, int column)
    {
        var up = resetAbove ? left : above[column];
        H263MotionVector upRight = default;
        if (column + 1 < above.Length)
        {
            upRight = resetAbove ? left : above[column + 1];
        }

        return MedianPredictor(left, up, upRight);
    }

    /// <summary>Takes the component-wise median of three boundary-adjusted candidates.</summary>
    /// <param name="left">The left vector.</param>
    /// <param name="above">The upper vector.</param>
    /// <param name="aboveRight">The upper-right vector.</param>
    /// <returns>The predicted displacement.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static H263MotionVector MedianPredictor(H263MotionVector left, H263MotionVector above, H263MotionVector aboveRight) =>
        new(Median(left.X, above.X, aboveRight.X), Median(left.Y, above.Y, aboveRight.Y));

    /// <summary>Writes the luma and chroma predictions of one macroblock.</summary>
    /// <param name="reference">The fully decoded preceding picture.</param>
    /// <param name="destination">The picture being reconstructed.</param>
    /// <param name="position">The position of the macroblock.</param>
    /// <param name="vector">The displacement for all its luma blocks.</param>
    /// <param name="motion">The picture's motion vector and rounding rules.</param>
    /// <exception cref="InvalidDataException">The vector exceeds the permitted reference range.</exception>
    internal static void Predict(VideoFrame reference, VideoFrame destination, H263MacroblockPosition position, H263MotionVector vector, H263PictureMotion motion)
    {
        const int Side = H263Format.MacroblockSide;
        if (motion.UsesExtendedVectors && !H263MotionBounds.ForExtended(
                reference.Width,
                reference.Height,
                position.Column * Side,
                position.Row * Side,
                motion.Mode == H263MotionMode.ExtendedLimited).Contains(vector))
        {
            throw new InvalidDataException("The H.263 extended motion vector exceeds its reference limits.");
        }

        PredictPlane(reference.Y, destination.Y, destination.Width, H263PredictionBlock.FromMacroblock(position, Side), vector, motion);
        var chroma = new H263MotionVector(RoundChroma(vector.X), RoundChroma(vector.Y));
        var chromaBlock = H263PredictionBlock.FromMacroblock(position, ChromaSide);
        PredictPlane(reference.U, destination.U, destination.ChromaWidth, chromaBlock, chroma, motion);
        PredictPlane(reference.V, destination.V, destination.ChromaWidth, chromaBlock, chroma, motion);
    }

    /// <summary>Interpolates a sample with the rounding rules in Figure 13.</summary>
    /// <param name="source">The packed reference plane.</param>
    /// <param name="offset">The integer part of the sample position.</param>
    /// <param name="halfColumn">One for horizontal interpolation or zero.</param>
    /// <param name="halfRow">One row stride for vertical interpolation or zero.</param>
    /// <param name="roundsDown">Whether to use the smaller rounding offsets.</param>
    /// <returns>The interpolated sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte Interpolate(ReadOnlySpan<byte> source, int offset, int halfColumn, int halfRow, bool roundsDown)
    {
        var lower = offset + halfRow;
        var sum = source[offset] + source[offset + halfColumn] + source[lower] + source[lower + halfColumn];
        return RoundInterpolated(sum, roundsDown, halfColumn != 0 && halfRow != 0);
    }

    /// <summary>Rounds the mean of four interpolation taps, including repeated taps on a whole-pixel axis.</summary>
    /// <param name="sum">The sum of the four reference samples.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    /// <param name="diagonal">Whether both axes use half-pixel interpolation.</param>
    /// <returns>The predicted sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte RoundInterpolated(int sum, bool roundsDown, bool diagonal)
    {
        const int AverageShift = 2;
        const int RoundingOffset = 2;
        var rounding = RoundingOffset;
        if (roundsDown)
        {
            rounding = diagonal ? 1 : 0;
        }

        return (byte)((sum + rounding) >> AverageShift);
    }

    /// <summary>Copies or interpolates one planar macroblock from the reference picture.</summary>
    /// <param name="source">The reference plane.</param>
    /// <param name="destination">The plane being written.</param>
    /// <param name="stride">The plane's visible width in samples.</param>
    /// <param name="block">The region in this plane's coordinates.</param>
    /// <param name="vector">The displacement in this plane's half-pixel units.</param>
    /// <param name="motion">The picture's motion vector rules.</param>
    /// <exception cref="InvalidDataException">The baseline vector points outside its reference picture.</exception>
    internal static void PredictPlane(
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        int stride,
        H263PredictionBlock block,
        H263MotionVector vector,
        H263PictureMotion motion)
    {
        var (left, top, side) = block;
        var referenceLeft = left + (vector.X >> 1);
        var referenceTop = top + (vector.Y >> 1);
        var output = destination[((top * stride) + left)..];
        if (referenceLeft >= 0 && referenceTop >= 0
            && referenceLeft + side + (vector.X & 1) <= stride && referenceTop + side + (vector.Y & 1) <= source.Length / stride)
        {
            PredictRows(source[((referenceTop * stride) + referenceLeft)..], output, stride, side, vector, motion.RoundsDown, Vector128.IsHardwareAccelerated);
            return;
        }

        if (!motion.ExtendsReference)
        {
            throw new InvalidDataException("The H.263 baseline motion vector points outside the picture.");
        }

        for (var row = 0; row < side; row++)
        {
            H263MotionEdges.PredictRow(source, output.Slice(row * stride, side), stride, referenceLeft, referenceTop + row, vector, motion.RoundsDown);
        }
    }

    /// <summary>Copies whole-pixel rows or applies the bilinear interpolation in H.263 Figure 13.</summary>
    /// <param name="source">The plane at the upper left reference sample.</param>
    /// <param name="destination">The plane at the first output sample.</param>
    /// <param name="stride">The row length in samples.</param>
    /// <param name="side">The number of rows and samples per row.</param>
    /// <param name="vector">The vector whose fractional bits select interpolation.</param>
    /// <param name="roundsDown">Whether to use the smaller rounding offsets.</param>
    /// <param name="vectorize">Whether to interpolate a row with vectors.</param>
    internal static void PredictRows(ReadOnlySpan<byte> source, Span<byte> destination, int stride, int side, H263MotionVector vector, bool roundsDown, bool vectorize)
    {
        var halfX = vector.X & 1;
        var halfY = (vector.Y & 1) * stride;
        for (var row = 0; row < side; row++)
        {
            var start = row * stride;
            if ((halfX | halfY) == 0)
            {
                source.Slice(start, side).CopyTo(destination[start..]);
                continue;
            }

            if (vectorize && side is H263AdvancedPrediction.BlockSide or H263Format.MacroblockSide)
            {
                StorePrediction(source, destination, start, halfX, halfY, roundsDown, side == Vector64<byte>.Count);
                continue;
            }

            for (var column = 0; column < side; column++)
            {
                var offset = start + column;
                destination[offset] = Interpolate(source, offset, halfX, halfY, roundsDown);
            }
        }
    }

    /// <summary>Reads one signed difference from the motion VLC table.</summary>
    /// <param name="bits">The reader at the start of the difference.</param>
    /// <returns>The difference, in half-luma-pixel units.</returns>
    /// <exception cref="InvalidDataException">The codeword is invalid or truncated.</exception>
    private static int ReadDifference(scoped ref MostSignificantBitReader bits)
    {
        var index = H263PictureCodes.MotionDifferences.Decode(ref bits);
        return index != PrefixCodeTable.Invalid && !bits.IsOverrun
            ? index - H263MotionRange.DifferenceBias
            : throw new InvalidDataException("Invalid H.263 motion difference.");
    }

    /// <summary>Finds the middle of three motion vector components.</summary>
    /// <param name="left">The component of the macroblock to the left.</param>
    /// <param name="above">The component of the macroblock immediately above.</param>
    /// <param name="aboveRight">The component of the macroblock to the upper right.</param>
    /// <returns>The predicted component.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Median(int left, int above, int aboveRight) => Math.Max(Math.Min(left, above), Math.Min(Math.Max(left, above), aboveRight));

    /// <summary>Converts from half-luma-pixel units to the chroma rounding in H.263 Table 18.</summary>
    /// <param name="component">The luma displacement.</param>
    /// <returns>The chroma displacement in half-pixel units.</returns>
    private static int RoundChroma(int component) => (component >> 1) | (component & 1);

    /// <summary>Interpolates a vector of samples without touching the bytes beyond the block's row.</summary>
    /// <param name="source">The packed plane starting at the first reference sample.</param>
    /// <param name="destination">The packed destination at the first predicted sample.</param>
    /// <param name="start">The start offset of the row.</param>
    /// <param name="halfColumn">One for horizontal interpolation or zero.</param>
    /// <param name="halfRow">The reference stride for vertical interpolation or zero.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    /// <param name="narrow">Whether the block needs eight rather than sixteen samples.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StorePrediction(
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        int start,
        int halfColumn,
        int halfRow,
        bool roundsDown,
        bool narrow)
    {
        var samples = H263MotionRows.Predict(source, start, halfColumn, halfRow, roundsDown, narrow);
        ref var output = ref MemoryMarshal.GetReference(destination);
        if (narrow)
        {
            samples.GetLower().StoreUnsafe(ref output, (nuint)start);
            return;
        }

        samples.StoreUnsafe(ref output, (nuint)start);
    }
}
