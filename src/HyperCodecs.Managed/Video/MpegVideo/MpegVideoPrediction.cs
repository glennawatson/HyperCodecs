// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Applies frame or field motion compensation to luma and native chroma planes.</summary>
internal static class MpegVideoPrediction
{
    /// <summary>Forms the prediction for one macroblock from its active references.</summary>
    /// <param name="frame">The picture being reconstructed.</param>
    /// <param name="address">The macroblock address in frame raster order.</param>
    /// <param name="plan">The available references and picture motion flags.</param>
    /// <param name="motion">The slice's active prediction directions and motion vectors.</param>
    internal static void Write(VideoFrame frame, int address, in MpegVideoSlicePlan plan, scoped ref MpegVideoMotionState motion)
    {
        if (plan.Picture.IsField)
        {
            WriteField(frame, address, plan, ref motion);
            return;
        }

        if (motion.Mode == MpegVideoMotionMode.DualPrime)
        {
            var reference = RequireReference(frame, plan.References.Forward);
            WriteDualPrime(frame, reference, address, motion.Forward.Top, motion.Differential, plan.Picture.TopFieldFirst);
            return;
        }

        var forward = (motion.Directions & MpegVideoMacroblockMode.Forward) != 0;
        if (forward)
        {
            WriteFrom(frame, address, plan.References.Forward, motion.Forward, motion.Mode, plan.Header.Forward, false);
        }

        if ((motion.Directions & MpegVideoMacroblockMode.Backward) != 0)
        {
            WriteFrom(frame, address, plan.References.Backward, motion.Backward, motion.Mode, plan.Header.Backward, forward);
        }
    }

    /// <summary>Converts a coded motion predictor to the half-sample lattice used by interpolation.</summary>
    /// <param name="vector">The active motion predictor.</param>
    /// <param name="code">Whether the predictor is on a whole-sample lattice.</param>
    /// <returns>The motion vector in half samples.</returns>
    internal static MpegVideoVector ToHalfPixel(MpegVideoVector vector, MpegVideoVectorCode code) =>
        code.FullPixel ? new(vector.X << 1, vector.Y << 1) : vector;

    /// <summary>Copies or averages a macroblock prediction from one reference frame.</summary>
    /// <param name="frame">The current coded surface.</param>
    /// <param name="address">The macroblock address.</param>
    /// <param name="reference">The required reference surface.</param>
    /// <param name="direction">The motion vector and selected reference field for each prediction.</param>
    /// <param name="mode">The selected frame or field motion lattice.</param>
    /// <param name="code">The MPEG-1 motion-vector precision flag.</param>
    /// <param name="average">Whether another direction already provided a prediction.</param>
    private static void WriteFrom(
        VideoFrame frame,
        int address,
        VideoFrame? reference,
        in MpegVideoMotionDirection direction,
        MpegVideoMotionMode mode,
        MpegVideoVectorCode code,
        bool average)
    {
        var source = RequireReference(frame, reference);
        if (mode == MpegVideoMotionMode.Frame)
        {
            WriteLattice(frame, source, address, ToHalfPixel(direction.Top, code), default, average);
            return;
        }

        var topVector = new MpegVideoVector(direction.Top.X, direction.Top.Y >> 1);
        var bottomVector = new MpegVideoVector(direction.Bottom.X, direction.Bottom.Y >> 1);
        WriteLattice(frame, source, address, topVector, new(1, direction.TopReference, 0, MpegVideoFieldRegion.Frame), average);
        WriteLattice(frame, source, address, bottomVector, new(1, direction.BottomReference, 1, MpegVideoFieldRegion.Frame), average);
    }

    /// <summary>Forms motion prediction in a picture containing only one field.</summary>
    /// <param name="frame">The current coded surface.</param>
    /// <param name="address">The address within the destination field.</param>
    /// <param name="plan">The picture structure and references.</param>
    /// <param name="motion">The active motion vectors and field selections.</param>
    private static void WriteField(VideoFrame frame, int address, in MpegVideoSlicePlan plan, scoped ref MpegVideoMotionState motion)
    {
        var parity = plan.Picture.Parity;
        var past = new MpegVideoFieldReferences(plan.References.Forward, plan.References.OtherField);
        if (motion.Mode == MpegVideoMotionMode.DualPrime)
        {
            WriteDualPrimeField(frame, address, past, motion.Forward.Top, motion.Differential, parity);
            return;
        }

        var forward = (motion.Directions & MpegVideoMacroblockMode.Forward) != 0;
        if (forward)
        {
            WriteFieldFrom(frame, address, past, motion.Forward, motion.Mode, parity, false);
        }

        if ((motion.Directions & MpegVideoMacroblockMode.Backward) != 0)
        {
            WriteFieldFrom(frame, address, new(plan.References.Backward, null), motion.Backward, motion.Mode, parity, forward);
        }
    }

    /// <summary>Predicts a complete field macroblock or two independent halves from one direction.</summary>
    /// <param name="frame">The destination surface.</param>
    /// <param name="address">The macroblock's address within the field.</param>
    /// <param name="references">The source fields available to this direction.</param>
    /// <param name="direction">The motion vector and reference parity of each region.</param>
    /// <param name="mode">Whether the macroblock uses 16 by 8 prediction.</param>
    /// <param name="parity">The destination field parity.</param>
    /// <param name="average">Whether to combine with a prior prediction.</param>
    private static void WriteFieldFrom(
        VideoFrame frame,
        int address,
        in MpegVideoFieldReferences references,
        in MpegVideoMotionDirection direction,
        MpegVideoMotionMode mode,
        int parity,
        bool average)
    {
        var reference = SelectField(frame, references, direction.TopReference, parity);
        var top = new MpegVideoVector(direction.Top.X, direction.Top.Y >> 1);
        if (mode != MpegVideoMotionMode.Field16By8)
        {
            WriteLattice(frame, reference, address, top, new(1, direction.TopReference, parity, MpegVideoFieldRegion.Whole), average);
            return;
        }

        WriteLattice(frame, reference, address, top, new(1, direction.TopReference, parity, MpegVideoFieldRegion.Upper), average);
        var bottom = new MpegVideoVector(direction.Bottom.X, direction.Bottom.Y >> 1);
        reference = SelectField(frame, references, direction.BottomReference, parity);
        WriteLattice(frame, reference, address, bottom, new(1, direction.BottomReference, parity, MpegVideoFieldRegion.Lower), average);
    }

    /// <summary>Predicts one coded field using its same-parity vector and the derived opposite-parity vector.</summary>
    /// <param name="frame">The current coded surface.</param>
    /// <param name="address">The address within the destination field.</param>
    /// <param name="references">The available previous anchor and completed field.</param>
    /// <param name="predictor">The same-parity vector in predictor units.</param>
    /// <param name="differential">The signed components of the opposite-parity differential.</param>
    /// <param name="parity">The current field parity.</param>
    private static void WriteDualPrimeField(
        VideoFrame frame,
        int address,
        in MpegVideoFieldReferences references,
        MpegVideoVector predictor,
        MpegVideoVector differential,
        int parity)
    {
        var same = new MpegVideoVector(predictor.X, predictor.Y >> 1);
        var otherParity = 1 - parity;
        var adjustment = parity == 0 ? -1 : 1;
        var opposite = new MpegVideoVector(ScaleHalf(same.X) + differential.X, ScaleHalf(same.Y) + differential.Y + adjustment);
        WriteLattice(frame, SelectField(frame, references, parity, parity), address, same, new(1, parity, parity, MpegVideoFieldRegion.Whole), false);
        WriteLattice(frame, SelectField(frame, references, otherParity, parity), address, opposite, new(1, otherParity, parity, MpegVideoFieldRegion.Whole), true);
    }

    /// <summary>Selects the first field of this frame if it is the valid opposite-parity reference.</summary>
    /// <param name="frame">The destination surface.</param>
    /// <param name="references">The candidates in decode order.</param>
    /// <param name="sourceParity">The signalled reference parity.</param>
    /// <param name="destinationParity">The parity currently being decoded.</param>
    /// <returns>The validated source surface for that field.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static VideoFrame SelectField(VideoFrame frame, in MpegVideoFieldReferences references, int sourceParity, int destinationParity) =>
        RequireReference(frame, sourceParity != destinationParity ? references.OtherField ?? references.Anchor : references.Anchor);

    /// <summary>Predicts each field from both parities of the previous reference picture.</summary>
    /// <param name="frame">The current coded surface.</param>
    /// <param name="reference">The previous validated anchor.</param>
    /// <param name="address">The macroblock's address in the frame.</param>
    /// <param name="predictor">The same-field vector stored in predictor units.</param>
    /// <param name="differential">The small differential for each opposite-field vector.</param>
    /// <param name="topFirst">Whether the top destination field is displayed first.</param>
    private static void WriteDualPrime(VideoFrame frame, VideoFrame reference, int address, MpegVideoVector predictor, MpegVideoVector differential, bool topFirst)
    {
        const int LongerDistance = 3;
        var same = new MpegVideoVector(predictor.X, predictor.Y >> 1);
        WriteLattice(frame, reference, address, same, new(1, 0, 0, MpegVideoFieldRegion.Frame), false);
        WriteLattice(frame, reference, address, same, new(1, 1, 1, MpegVideoFieldRegion.Frame), false);
        var topDistance = topFirst ? 1 : LongerDistance;
        var bottomDistance = topFirst ? LongerDistance : 1;
        var top = new MpegVideoVector(ScaleHalf(same.X * topDistance) + differential.X, ScaleHalf(same.Y * topDistance) + differential.Y - 1);
        var bottom = new MpegVideoVector(ScaleHalf(same.X * bottomDistance) + differential.X, ScaleHalf(same.Y * bottomDistance) + differential.Y + 1);
        WriteLattice(frame, reference, address, top, new(1, 1, 0, MpegVideoFieldRegion.Frame), true);
        WriteLattice(frame, reference, address, bottom, new(1, 0, 1, MpegVideoFieldRegion.Frame), true);
    }

    /// <summary>Halves a signed motion component and rounds half-integers away from zero.</summary>
    /// <param name="value">The component before division.</param>
    /// <returns>The rounded component.</returns>
    private static int ScaleHalf(int value) => (value + (value > 0 ? 1 : 0)) >> 1;

    /// <summary>Checks a prediction reference has the same coded grid as the destination.</summary>
    /// <param name="frame">The destination geometry.</param>
    /// <param name="reference">The requested prediction surface.</param>
    /// <returns>The usable reference surface.</returns>
    /// <exception cref="InvalidDataException">The surface is absent or has a different geometry.</exception>
    private static VideoFrame RequireReference(VideoFrame frame, VideoFrame? reference)
    {
        if (reference is null || reference.Width != frame.Width || reference.Height != frame.Height
            || reference.ChromaWidth != frame.ChromaWidth || reference.ChromaHeight != frame.ChromaHeight)
        {
            throw new InvalidDataException("An MPEG predicted macroblock has no matching reference picture.");
        }

        return reference;
    }

    /// <summary>Predicts a macroblock on one lattice of the source and destination components.</summary>
    /// <param name="frame">The current coded surface.</param>
    /// <param name="reference">The reference surface after layout validation.</param>
    /// <param name="address">The macroblock's address in the destination.</param>
    /// <param name="vector">The motion vector in half samples on the selected lattice.</param>
    /// <param name="lattice">The parity and row spacing of both surfaces.</param>
    /// <param name="average">Whether to combine with an earlier prediction.</param>
    private static void WriteLattice(VideoFrame frame, VideoFrame reference, int address, MpegVideoVector vector, in MpegVideoPredictionLattice lattice, bool average)
    {
        const int Side = MpegVideoSequence.MacroblockSide;
        var columns = frame.Width / Side;
        var left = (address % columns) * Side;
        var fullHeight = lattice.Region == MpegVideoFieldRegion.Frame ? Side : Side + Side;
        var top = ((address / columns) * fullHeight) + (lattice.Region == MpegVideoFieldRegion.Lower ? Side : 0);
        var rows = lattice.Region == MpegVideoFieldRegion.Whole ? fullHeight : Side;
        var luma = GetBlock(new(frame.Width, frame.Height, left, top, Side, rows), vector, lattice);
        WritePlane(reference.Y, frame.Y, luma, average);

        var horizontal = frame.HorizontalChromaShift;
        var vertical = frame.VerticalChromaShift;
        var chromaVector = new MpegVideoVector(vector.X / (1 << horizontal), vector.Y / (1 << vertical));
        var chroma = GetBlock(new(frame.ChromaWidth, frame.ChromaHeight, left >> horizontal, top >> vertical, Side >> horizontal, rows >> vertical), chromaVector, lattice);
        WritePlane(reference.U, frame.U, chroma, average);
        WritePlane(reference.V, frame.V, chroma, average);
    }

    /// <summary>Checks every interpolated sample of a motion-compensated region lies in the reference.</summary>
    /// <param name="region">The plane size and predicted macroblock rectangle.</param>
    /// <param name="vector">The prediction displacement in half samples.</param>
    /// <param name="lattice">The source and destination parity and row spacing.</param>
    /// <returns>The validated source region.</returns>
    /// <exception cref="InvalidDataException">The motion vector selects samples outside the coded picture.</exception>
    private static MpegVideoPredictionBlock GetBlock(in MpegVideoPredictionRegion region, MpegVideoVector vector, in MpegVideoPredictionLattice lattice)
    {
        var x = region.Left + (vector.X >> 1);
        var y = (region.Top >> lattice.LineShift) + (vector.Y >> 1);
        var halfX = vector.X & 1;
        var halfY = vector.Y & 1;
        var rows = region.Rows >> lattice.LineShift;
        if (x < 0 || y < 0 || x + region.Columns + halfX > region.Width || y + rows + halfY > (region.Height >> lattice.LineShift))
        {
            throw new InvalidDataException("An MPEG motion vector selects samples outside its coded reference picture.");
        }

        var stride = region.Width << lattice.LineShift;
        var sourceOffset = (y * stride) + (lattice.SourceParity * region.Width) + x;
        var destinationOffset = ((region.Top + lattice.DestinationParity) * region.Width) + region.Left;
        return new(sourceOffset, destinationOffset, stride, region.Columns, rows, halfX, halfY);
    }

    /// <summary>Writes the motion-compensated rows of one component.</summary>
    /// <param name="source">The reference component.</param>
    /// <param name="destination">The destination component.</param>
    /// <param name="block">The source block position and interpolation flags.</param>
    /// <param name="average">Whether to combine with the other prediction direction.</param>
    private static void WritePlane(ReadOnlySpan<byte> source, Span<byte> destination, in MpegVideoPredictionBlock block, bool average)
    {
        for (var row = 0; row < block.RowCount; row++)
        {
            var distance = row * block.Stride;
            var line = destination.Slice(block.DestinationOffset + distance, block.ColumnCount);
            var reference = source[(block.SourceOffset + distance)..];
            if (!average && (block.HalfX | block.HalfY) == 0)
            {
                reference[..line.Length].CopyTo(line);
                continue;
            }

            Interpolate(reference, line, block.HalfX, block.HalfY * block.Stride, average);
        }
    }

    /// <summary>Interpolates half samples without rounding the horizontal and vertical steps separately.</summary>
    /// <param name="source">The current reference row and any following row.</param>
    /// <param name="line">The prediction row.</param>
    /// <param name="afterColumn">One when interpolating horizontally.</param>
    /// <param name="afterRow">The next reference row's relative start when interpolating vertically.</param>
    /// <param name="average">Whether to combine with the other prediction direction.</param>
    private static void Interpolate(ReadOnlySpan<byte> source, Span<byte> line, int afterColumn, int afterRow, bool average)
    {
        const int FourSampleShift = 2;
        const int FourSampleBias = 2;
        for (var x = 0; x < line.Length; x++)
        {
            var sum = source[x] + source[x + afterColumn] + source[x + afterRow] + source[x + afterRow + afterColumn];
            var prediction = (sum + FourSampleBias) >> FourSampleShift;
            line[x] = (byte)(average ? (prediction + line[x] + 1) >> 1 : prediction);
        }
    }
}
