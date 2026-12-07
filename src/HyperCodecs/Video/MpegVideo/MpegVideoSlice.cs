// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Reconstructs one slice and checks the order of its coded and skipped macroblocks.</summary>
internal static class MpegVideoSlice
{
    /// <summary>The longest macroblock address code.</summary>
    private const int AddressBits = 11;

    /// <summary>The stuffing code permitted in MPEG-1 macroblock addresses.</summary>
    private const uint Stuffing = 0xF;

    /// <summary>The macroblock address extension code (H.262 Table B-1).</summary>
    private const uint Escape = 8;

    /// <summary>The number of addresses added by each escape.</summary>
    private const int EscapeIncrement = 33;

    /// <summary>The number of DC predictors in an MPEG video slice.</summary>
    private const int Components = 3;

    /// <summary>Decodes a slice and advances the number of completely reconstructed macroblocks.</summary>
    /// <param name="marker">The slice start code's vertical position.</param>
    /// <param name="source">The slice data after its start code.</param>
    /// <param name="frame">The current output picture.</param>
    /// <param name="plan">The current sequence and picture configuration.</param>
    /// <param name="weights">The luma followed by chroma matrices.</param>
    /// <param name="covered">The next expected macroblock address.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    /// <exception cref="InvalidDataException">The slice is truncated, out of sequence or overlaps a preceding slice.</exception>
    internal static void Read(
        byte marker,
        ReadOnlySpan<byte> source,
        VideoFrame frame,
        in MpegVideoSlicePlan plan,
        ReadOnlySpan<byte> weights,
        ref int covered,
        CancellationToken cancellationToken)
    {
        var bits = new MsbBitReader(source);
        var row = ReadRow(ref bits, marker, plan.Sequence);
        var scale = ReadHeader(ref bits, plan, cancellationToken);
        ValidateRow(row, plan, covered);
        var columns = plan.Sequence.Columns;
        Span<int> predictors = stackalloc int[Components];
        ResetCoefficientPredictors(predictors, plan.Picture.ExtraConstantCoefficientBits);
        MpegVideoMotionState motion = default;
        var rowStart = row * columns;
        var address = rowStart - 1;
        var limit = columns * (plan.Sequence.Mpeg2 ? row + 1 : plan.Rows);
        var predicted = plan.Header.Type is MpegVideoPictureType.Predictive or MpegVideoPictureType.Bidirectional;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var next = ReadAddress(ref bits, plan.Sequence.Mpeg2, address, limit, cancellationToken);
            if (next < covered || (next != covered && (address < rowStart || !predicted)))
            {
                throw new InvalidDataException("An MPEG slice omits or overlaps a macroblock.");
            }

            if (next != covered)
            {
                WriteSkipped(frame, plan, ref motion, covered, next, cancellationToken);
                ResetCoefficientPredictors(predictors, plan.Picture.ExtraConstantCoefficientBits);
            }

            scale = ReadMacroblock(ref bits, frame, plan, new(weights, predictors, scale), ref motion, next);
            address = next;
            covered = next + 1;
        }
        while (bits.Peek(AddressBits) != 0);

        ReadPadding(ref bits, cancellationToken);
    }

    /// <summary>Reads a coded macroblock's prediction, transform layout and residuals.</summary>
    /// <param name="bits">The slice cursor at the macroblock type.</param>
    /// <param name="frame">The current coded surface.</param>
    /// <param name="plan">The active sequence and picture headers.</param>
    /// <param name="quantization">The quantizer scale, weights and DC predictors for this slice.</param>
    /// <param name="motion">The current motion predictors.</param>
    /// <param name="address">The checked macroblock address within the picture.</param>
    /// <returns>The active scale after reading the macroblock.</returns>
    private static int ReadMacroblock(
        scoped ref MsbBitReader bits,
        VideoFrame frame,
        in MpegVideoSlicePlan plan,
        scoped MpegVideoSliceQuantization quantization,
        scoped ref MpegVideoMotionState motion,
        int address)
    {
        var mode = MpegVideoMacroblockModes.Read(ref bits, plan.Header.Type);
        var lattice = MpegVideoMacroblockModes.ReadMotionMode(ref bits, mode, plan.Picture);
        var fieldDct = ReadDctType(ref bits, mode, plan.Picture);
        var scale = (mode & MpegVideoMacroblockMode.Quantizer) != 0
            ? MpegVideoQuantization.ReadScale(ref bits, plan.Sequence.Mpeg2, plan.Picture.NonlinearScale)
            : quantization.Scale;

        var intra = (mode & MpegVideoMacroblockMode.Intra) != 0;
        if (intra)
        {
            if (plan.Picture.ConcealmentVectors)
            {
                motion.ReadConcealment(ref bits, plan);
            }
            else
            {
                motion = default;
            }
        }
        else
        {
            ResetCoefficientPredictors(quantization.Predictors, plan.Picture.ExtraConstantCoefficientBits);
            motion.Read(ref bits, mode, plan, lattice);
            MpegVideoPrediction.Write(frame, address, plan, ref motion);
        }

        var pattern = MpegVideoMacroblockModes.ReadPattern(ref bits, mode, plan.Sequence);
        if (pattern != 0)
        {
            MpegVideoMacroblockBlocks.Read(ref bits, frame, plan, new(address, scale, pattern, intra, fieldDct), quantization.Weights, quantization.Predictors);
        }

        return scale;
    }

    /// <summary>Predicts the uncoded macroblocks indicated by a macroblock address gap.</summary>
    /// <param name="frame">The destination of the skipped macroblocks.</param>
    /// <param name="plan">The picture type and available references.</param>
    /// <param name="motion">The preceding prediction in the same slice.</param>
    /// <param name="first">The first skipped macroblock address.</param>
    /// <param name="end">The first coded macroblock after the gap.</param>
    /// <param name="cancellationToken">Cancels between skipped macroblocks.</param>
    /// <exception cref="InvalidDataException">A skipped B macroblock lacks an earlier prediction.</exception>
    private static void WriteSkipped(
        VideoFrame frame,
        in MpegVideoSlicePlan plan,
        scoped ref MpegVideoMotionState motion,
        int first,
        int end,
        CancellationToken cancellationToken)
    {
        if (plan.Header.Type == MpegVideoPictureType.Predictive)
        {
            motion.UseZeroForward(plan.Picture);
        }
        else if (motion.Directions == MpegVideoMacroblockMode.None)
        {
            throw new InvalidDataException("A skipped MPEG B macroblock has no preceding motion vector.");
        }

        motion.UseSkippedLattice(plan.Picture);
        for (var address = first; address < end; address++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MpegVideoPrediction.Write(frame, address, plan, ref motion);
        }
    }

    /// <summary>Resets each component's intra prediction after an inter macroblock or at slice start.</summary>
    /// <param name="predictors">The three component predictors.</param>
    /// <param name="precision">The additional DC precision in bits.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ResetCoefficientPredictors(Span<int> predictors, int precision) => predictors.Fill(1 << (VideoFrame.ByteSampleBits - 1 + precision));

    /// <summary>Rejects slices outside the next uncovered row of a restricted slice grid.</summary>
    /// <param name="row">The macroblock row of the new slice.</param>
    /// <param name="plan">The active picture dimensions and structure.</param>
    /// <param name="covered">The number of macroblocks already reconstructed.</param>
    /// <exception cref="InvalidDataException">The slice would leave a gap or overlap an earlier slice.</exception>
    private static void ValidateRow(int row, in MpegVideoSlicePlan plan, int covered)
    {
        var columns = plan.Sequence.Columns;
        if (row >= plan.Rows || covered < row * columns || covered >= (row + 1) * columns)
        {
            throw new InvalidDataException("MPEG slice is not in raster order.");
        }
    }

    /// <summary>Reads an optional transform layout flag in a frame picture.</summary>
    /// <param name="bits">The slice after the optional motion mode.</param>
    /// <param name="mode">The coded macroblock features.</param>
    /// <param name="picture">The picture structure and frame prediction flag.</param>
    /// <returns>Whether the transform blocks are grouped by field.</returns>
    private static bool ReadDctType(scoped ref MsbBitReader bits, MpegVideoMacroblockMode mode, in MpegVideoPictureCoding picture) =>
        !picture.IsField && !picture.FramePrediction && (mode & (MpegVideoMacroblockMode.Intra | MpegVideoMacroblockMode.Pattern)) != 0 && bits.ReadBit();

    /// <summary>Reads the full slice row, including the extra bits of a tall MPEG-2 sequence.</summary>
    /// <param name="bits">The start of the slice data.</param>
    /// <param name="marker">The position in the start code.</param>
    /// <param name="sequence">The active sequence geometry.</param>
    /// <returns>The zero-based row.</returns>
    /// <exception cref="InvalidDataException">The extended slice position exceeds seven bits.</exception>
    private static int ReadRow(scoped ref MsbBitReader bits, byte marker, MpegVideoSequence sequence)
    {
        const int ExtendedHeight = 2800;
        const int PositionBits = 7;
        const int ExtensionBits = 3;
        var row = marker - 1;
        if (sequence.Mpeg2 && sequence.Height > ExtendedHeight)
        {
            if (row >= (1 << PositionBits))
            {
                throw new InvalidDataException("The slice start code exceeds the extended MPEG-2 slice row range.");
            }

            row += (int)bits.Read(ExtensionBits) << PositionBits;
        }

        return row;
    }

    /// <summary>Reads the scale and skips the optional slice information.</summary>
    /// <param name="bits">The header at quantiser_scale_code.</param>
    /// <param name="plan">The active scale mapping.</param>
    /// <param name="cancellationToken">Cancels while reading the optional slice information.</param>
    /// <returns>The initial quantizer scale.</returns>
    private static int ReadHeader(scoped ref MsbBitReader bits, in MpegVideoSlicePlan plan, CancellationToken cancellationToken)
    {
        const int SliceExtensionBits = 9;
        var scale = MpegVideoQuantization.ReadScale(ref bits, plan.Sequence.Mpeg2, plan.Picture.NonlinearScale);
        if (plan.Sequence.Mpeg2 && bits.Peek(1) != 0)
        {
            bits.Skip(SliceExtensionBits);
        }

        MpegVideoHeaders.ReadExtraInformation(ref bits, cancellationToken);
        MpegVideoHeaders.RequireComplete(ref bits);
        return scale;
    }

    /// <summary>Reads an address increment including escapes and permitted MPEG-1 stuffing.</summary>
    /// <param name="bits">The slice position at the address.</param>
    /// <param name="mpeg2">Whether MPEG-2 prohibits address stuffing.</param>
    /// <param name="address">The previous macroblock address.</param>
    /// <param name="limit">The first address outside the current slice's range.</param>
    /// <param name="cancellationToken">Cancels while skipping address stuffing.</param>
    /// <returns>The next coded macroblock address.</returns>
    /// <exception cref="InvalidDataException">The address is truncated or exceeds the coded range.</exception>
    private static int ReadAddress(scoped ref MsbBitReader bits, bool mpeg2, int address, int limit, CancellationToken cancellationToken)
    {
        for (var code = bits.Peek(AddressBits); code == Escape || (!mpeg2 && code == Stuffing); code = bits.Peek(AddressBits))
        {
            cancellationToken.ThrowIfCancellationRequested();
            bits.Skip(AddressBits);
            if (code != Escape)
            {
                continue;
            }

            address += EscapeIncrement;
            if (address >= limit)
            {
                throw new InvalidDataException("An MPEG macroblock address exceeds the slice range.");
            }
        }

        address += 1 + MpegVideoVlc.Read(ref bits, MpegVideoVlcTables.Increment);
        if (address >= limit)
        {
            throw new InvalidDataException("An MPEG macroblock address exceeds the slice range.");
        }

        return address;
    }

    /// <summary>Checks the zero bits before the next start code.</summary>
    /// <param name="bits">The slice at its end padding.</param>
    /// <param name="cancellationToken">Cancels during long stretches of padding.</param>
    /// <exception cref="InvalidDataException">Nonzero data follows the last macroblock.</exception>
    private static void ReadPadding(scoped ref MsbBitReader bits, CancellationToken cancellationToken)
    {
        const int MaximumRead = 32;
        MpegVideoHeaders.RequireComplete(ref bits);
        while (bits.BitsLeft > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (bits.Read((int)Math.Min(MaximumRead, bits.BitsLeft)) != 0)
            {
                throw new InvalidDataException("Invalid data after the final MPEG macroblock in a slice.");
            }
        }
    }
}
