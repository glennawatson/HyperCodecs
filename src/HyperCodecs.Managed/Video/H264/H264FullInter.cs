// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Predicts the samples of an inter macroblock from the reference pictures (clause 8.4.2 of ITU-T H.264).</summary>
internal static class H264FullInter
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The weight denominator of implicit weights.</summary>
    private const int ImplicitDenominator = 5;

    /// <summary>The weight each prediction gets when implicit weights fall back to a plain average.</summary>
    private const int ImplicitHalf = 32;

    /// <summary>The sum of the two implicit weights.</summary>
    private const int ImplicitTotal = 64;

    /// <summary>The smallest implicit weight.</summary>
    private const int ImplicitMinimum = -64;

    /// <summary>The largest implicit weight.</summary>
    private const int ImplicitMaximum = 128;

    /// <summary>The bits an implicit factor drops to give a weight.</summary>
    private const int ImplicitShift = 2;

    /// <summary>The bit depth at which offsets have their own scale.</summary>
    private const int BaseDepth = 8;

    /// <summary>The offset in eighths of a chroma sample between fields of opposite parity.</summary>
    private const int ParityOffset = 2;

    /// <summary>The number of fraction bits of a quarter sample.</summary>
    private const int QuarterMask = 3;

    /// <summary>The number of fraction bits of an eighth sample.</summary>
    private const int EighthMask = 7;

    /// <summary>The bits of a quarter sample position.</summary>
    private const int QuarterBits = 2;

    /// <summary>The bits of an eighth sample position.</summary>
    private const int EighthBits = 3;

    /// <summary>Predicts every sample of the current inter macroblock and writes it into the frame.</summary>
    /// <param name="slice">The slice.</param>
    internal static void Predict(H264FullSlice slice)
    {
        if (IsUniform(slice, new(0, 0, H264FullTables.MacroblockSize, H264FullTables.MacroblockSize)))
        {
            PredictUnit(slice, new(0, 0, H264FullTables.MacroblockSize, H264FullTables.MacroblockSize));
            return;
        }

        for (var quarter = 0; quarter < H264FullPicture.QuartersPerMacroblock; quarter++)
        {
            var x = (quarter & 1) * H264FullTables.BigBlockSize;
            var y = (quarter >> 1) * H264FullTables.BigBlockSize;
            var area = new H264FullArea(x, y, H264FullTables.BigBlockSize, H264FullTables.BigBlockSize);
            if (IsUniform(slice, area))
            {
                PredictUnit(slice, area);
                continue;
            }

            for (var block = 0; block < H264FullPicture.QuartersPerMacroblock; block++)
            {
                PredictUnit(slice, new(x + ((block & 1) * H264FullTables.BlockSize), y + ((block >> 1) * H264FullTables.BlockSize), H264FullTables.BlockSize, H264FullTables.BlockSize));
            }
        }
    }

    /// <summary>Gets the weight and offset of a reference picture for a colour plane, which are the defaults when the table is shorter than the index.</summary>
    /// <param name="list">The weights of the list.</param>
    /// <param name="index">The index in the weight list.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="slice">The slice.</param>
    /// <param name="weight">Receives the weight.</param>
    /// <param name="offset">Receives the offset.</param>
    internal static void Pick(ReadOnlySpan<H264Weight> list, int index, int plane, H264FullSlice slice, out int weight, out int offset)
    {
        var entry = index < list.Length ? list[index] : default;
        if (plane == 0 || slice.SequenceParameterSet.SeparateColourPlanes)
        {
            weight = entry.LumaWeight;
            offset = entry.LumaOffset;
        }
        else if (plane == 1)
        {
            weight = entry.BlueWeight;
            offset = entry.BlueOffset;
        }
        else
        {
            weight = entry.RedWeight;
            offset = entry.RedOffset;
        }
    }

    /// <summary>Checks whether a square region of the macroblock has the same references and motion vectors everywhere.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="area">The region.</param>
    /// <returns>Whether the region can be predicted as one block.</returns>
    private static bool IsUniform(H264FullSlice slice, H264FullArea area)
    {
        var picture = slice.Picture;
        var address = slice.Macroblock.Address;
        for (var list = 0; list < H264FullSlice.ListCount; list++)
        {
            var references = picture.ReferenceIndices[list];
            var vectors = picture.Vectors[list];
            var firstQuarter = (address * H264FullPicture.QuartersPerMacroblock) + ((area.Y >> 3) << 1) + (area.X >> 3);
            var firstVector = (address * H264FullPicture.VectorsPerMacroblock) + ((((area.Y >> 2) * H264FullTables.BlocksAcross) + (area.X >> 2)) << 1);
            for (var row = area.Y >> 2; row < (area.Y + area.Height) >> 2; row++)
            {
                for (var column = area.X >> 2; column < (area.X + area.Width) >> 2; column++)
                {
                    var quarter = (address * H264FullPicture.QuartersPerMacroblock) + ((row >> 1) << 1) + (column >> 1);
                    var vector = (address * H264FullPicture.VectorsPerMacroblock) + (((row * H264FullTables.BlocksAcross) + column) << 1);
                    var sameVector = vectors[vector] == vectors[firstVector] && vectors[vector + 1] == vectors[firstVector + 1];
                    if (references[quarter] != references[firstQuarter] || (references[quarter] >= 0 && !sameVector))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    /// <summary>Predicts one block that has a single motion for each list, in every colour plane.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="area">The block in luma samples.</param>
    private static void PredictUnit(H264FullSlice slice, H264FullArea area)
    {
        var planes = slice.ChromaArrayType == 0 ? 1 : H264FullFrame.PlaneCount;
        for (var plane = 0; plane < planes; plane++)
        {
            PredictPlane(slice, plane, area);
        }
    }

    /// <summary>Predicts one block in one colour plane.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="area">The block in luma samples.</param>
    /// <exception cref="InvalidDataException">The macroblock uses no reference picture.</exception>
    private static void PredictPlane(H264FullSlice slice, int plane, H264FullArea area)
    {
        var picture = slice.Picture;
        var quarter = (slice.Macroblock.Address * H264FullPicture.QuartersPerMacroblock) + ((area.Y >> 3) << 1) + (area.X >> 3);
        var vector = (slice.Macroblock.Address * H264FullPicture.VectorsPerMacroblock) + ((((area.Y >> 2) * H264FullTables.BlocksAcross) + (area.X >> 2)) << 1);
        var block = BlockInPlane(slice, plane, area);
        var used = 0;
        Span<int> references = stackalloc int[H264FullSlice.ListCount];
        for (var list = 0; list < H264FullSlice.ListCount; list++)
        {
            references[list] = picture.ReferenceIndices[list][quarter];
            if (references[list] < 0)
            {
                continue;
            }

            used |= 1 << list;
            var motion = new H264FullVector(picture.Vectors[list][vector], picture.Vectors[list][vector + 1]);
            PredictList(slice, plane, new(list, references[list], motion), block);
        }

        if (used == 0)
        {
            throw new InvalidDataException("An H.264 inter macroblock uses no reference picture.");
        }

        Combine(slice, plane, used, references, block);
    }

    /// <summary>Gets the block as it lies in a colour plane, which is smaller than the luma plane when the chroma is subsampled.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="area">The block in luma samples.</param>
    /// <returns>The block in samples of the plane.</returns>
    private static H264FullArea BlockInPlane(H264FullSlice slice, int plane, H264FullArea area)
    {
        if (plane == 0 || slice.ChromaArrayType is not (1 or Twice))
        {
            return area;
        }

        var wide = slice.SequenceParameterSet.ChromaWidthDivisor;
        var high = slice.SequenceParameterSet.ChromaHeightDivisor;
        return new(area.X / wide, area.Y / high, area.Width / wide, area.Height / high);
    }

    /// <summary>Predicts a block from the reference picture of one list.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="motion">The list, reference index and luma motion vector.</param>
    /// <param name="block">The block in samples of the plane.</param>
    /// <exception cref="InvalidDataException">The reference picture is not there.</exception>
    private static void PredictList(H264FullSlice slice, int plane, H264FullListMotion motion, H264FullArea block)
    {
        var entry = slice.ReferenceOf(motion.List, motion.Reference);
        if (entry.Frame is not { } frame)
        {
            throw new InvalidDataException("An H.264 macroblock refers to a picture that is not there.");
        }

        var framePlane = H264FullNeighbours.FramePlane(slice, plane);
        var frameWidth = frame.PlaneWidth(framePlane);
        var isField = entry.Structure != H264FullStructure.Frame;
        var source = new H264FullInterpolation.Plane(
            frame.Plane(framePlane),
            entry.Structure == H264FullStructure.Bottom ? frameWidth : 0,
            isField ? frameWidth * Twice : frameWidth,
            frameWidth,
            isField ? frame.PlaneHeight(framePlane) >> 1 : frame.PlaneHeight(framePlane));
        var macroblock = slice.Macroblock;
        var originX = macroblock.Column * H264FullTables.MacroblockSize;
        var originY = (slice.MacroblockAdaptiveFrameField && macroblock.Field ? macroblock.Row >> 1 : macroblock.Row) * H264FullTables.MacroblockSize;
        var vector = motion.Vector;
        var result = slice.Work.Predictions[motion.List];
        if (plane == 0 || slice.ChromaArrayType == Thrice)
        {
            var area = new H264FullArea(originX + block.X + (vector.X >> QuarterBits), originY + block.Y + (vector.Y >> QuarterBits), block.Width, block.Height);
            H264FullInterpolation.Luma(slice.Work, source, area, vector.X & QuarterMask, vector.Y & QuarterMask, slice.MaxSample(plane), result);
            return;
        }

        var origin = new H264FullArea(
            (originX / slice.SequenceParameterSet.ChromaWidthDivisor) + block.X,
            (originY / slice.SequenceParameterSet.ChromaHeightDivisor) + block.Y,
            block.Width,
            block.Height);
        PredictChroma(slice, entry, source, vector, origin, result);
    }

    /// <summary>Predicts a block of subsampled chroma.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="entry">The reference picture.</param>
    /// <param name="source">The reference plane.</param>
    /// <param name="vector">The luma motion vector.</param>
    /// <param name="origin">The block in the chroma plane, before the motion vector is added.</param>
    /// <param name="result">Receives the predicted samples.</param>
    private static void PredictChroma(H264FullSlice slice, H264FullReferenceListEntry entry, H264FullInterpolation.Plane source, H264FullVector vector, H264FullArea origin, int[] result)
    {
        var verticalVector = vector.Y + ParityAdjustment(slice, entry);
        var left = origin.X + (vector.X >> EighthBits);
        var isFourTwoZero = slice.ChromaArrayType == 1;
        var top = origin.Y + (verticalVector >> (isFourTwoZero ? EighthBits : QuarterBits));
        var fractionY = isFourTwoZero ? verticalVector & EighthMask : (verticalVector & QuarterMask) << 1;
        H264FullInterpolation.Chroma(source, new(left, top, origin.Width, origin.Height), vector.X & EighthMask, fractionY, result);
    }

    /// <summary>Works out how much chroma of a field is shifted when the reference field has the other parity (clause 8.4.1.4).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="entry">The reference picture.</param>
    /// <returns>The amount to add to the vertical component of the vector, in eighths of a chroma sample.</returns>
    private static int ParityAdjustment(H264FullSlice slice, H264FullReferenceListEntry entry)
    {
        if (slice.ChromaArrayType != 1 || !(slice.FieldPicture || slice.UsesFieldLists))
        {
            return 0;
        }

        var currentBottom = slice.FieldPicture ? slice.Structure == H264FullStructure.Bottom : slice.Macroblock.IsBottom;
        var referenceBottom = entry.Structure == H264FullStructure.Bottom;
        if (currentBottom == referenceBottom)
        {
            return 0;
        }

        return currentBottom ? ParityOffset : -ParityOffset;
    }

    /// <summary>Combines the predictions of the lists with the weights that apply and writes the result into the frame.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="used">The lists that were predicted, as bits.</param>
    /// <param name="references">The reference index of each list.</param>
    /// <param name="block">The block in samples of the plane.</param>
    private static void Combine(H264FullSlice slice, int plane, int used, ReadOnlySpan<int> references, H264FullArea block)
    {
        var weights = WeightsOf(slice, plane, used, references);
        var geometry = H264FullNeighbours.GeometryOf(slice, plane, slice.Macroblock.Address);
        var samples = slice.Frame.Plane(H264FullNeighbours.FramePlane(slice, plane));
        var maximum = slice.MaxSample(plane);
        var predictions = slice.Work.Predictions;
        var single = predictions[(used & 1) != 0 ? 0 : 1];
        for (var row = 0; row < block.Height; row++)
        {
            var origin = geometry.Base + ((block.Y + row) * geometry.Step) + block.X;
            for (var column = 0; column < block.Width; column++)
            {
                var index = (row * block.Width) + column;
                var value = used == Thrice ? BlendBoth(predictions[0][index], predictions[1][index], weights) : BlendOne(single[index], weights);
                samples[origin + column] = (ushort)Math.Clamp(value, 0, maximum);
            }
        }
    }

    /// <summary>Blends the predictions of both lists of one sample.</summary>
    /// <param name="first">The sample predicted from list 0.</param>
    /// <param name="second">The sample predicted from list 1.</param>
    /// <param name="weights">The weights.</param>
    /// <returns>The blended sample before it is limited to the range of samples.</returns>
    private static int BlendBoth(int first, int second, H264FullWeights weights)
    {
        if (!weights.Explicit)
        {
            return (first + second + 1) >> 1;
        }

        var weighted = (first * weights.Weight0) + (second * weights.Weight1) + (1 << weights.Denominator);
        return (weighted >> (weights.Denominator + 1)) + ((weights.Offset0 + weights.Offset1 + 1) >> 1);
    }

    /// <summary>Weights the prediction of one list of one sample.</summary>
    /// <param name="sample">The predicted sample.</param>
    /// <param name="weights">The weights.</param>
    /// <returns>The weighted sample before it is limited to the range of samples.</returns>
    private static int BlendOne(int sample, H264FullWeights weights)
    {
        if (!weights.Explicit)
        {
            return sample;
        }

        var rounding = weights.Denominator < 1 ? 0 : 1 << (weights.Denominator - 1);
        return (((sample * weights.Weight0) + rounding) >> weights.Denominator) + weights.Offset0;
    }

    /// <summary>Works out the weights that apply to a block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="used">The lists that were predicted, as bits.</param>
    /// <param name="references">The reference index of each list.</param>
    /// <returns>The weights.</returns>
    private static H264FullWeights WeightsOf(H264FullSlice slice, int plane, int used, ReadOnlySpan<int> references)
    {
        var pictureParameterSet = slice.PictureParameterSet;
        if (slice.IsBidirectional && pictureParameterSet.WeightedBidirectionalPredictionIndicator == Twice)
        {
            return used == Thrice ? ImplicitWeights(slice, references) : H264FullWeights.Default;
        }

        var isExplicit = slice.IsBidirectional ? pictureParameterSet.WeightedBidirectionalPredictionIndicator == 1 : pictureParameterSet.WeightedPrediction;
        return slice.Weights is null || !isExplicit ? H264FullWeights.Default : ExplicitWeights(slice, plane, used, references);
    }

    /// <summary>Reads the weights a slice header carries for the references of a block.</summary>
    /// <param name="slice">The slice, which has a weight table.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="used">The lists that were predicted, as bits.</param>
    /// <param name="references">The reference index of each list.</param>
    /// <returns>The weights.</returns>
    private static H264FullWeights ExplicitWeights(H264FullSlice slice, int plane, int used, ReadOnlySpan<int> references)
    {
        var table = RequiredState.Value(slice.Weights);
        var denominator = plane == 0 || slice.SequenceParameterSet.SeparateColourPlanes ? table.LumaLog2Denominator : table.ChromaLog2Denominator;
        var scale = 1 << (slice.BitDepth(plane) - BaseDepth);
        var shift = slice.UsesFieldLists ? 1 : 0;
        var weight0 = 0;
        var offset0 = 0;
        var weight1 = 0;
        var offset1 = 0;
        if ((used & 1) != 0)
        {
            Pick(table.List0Weights, references[0] >> shift, plane, slice, out weight0, out offset0);
        }

        if ((used & Twice) != 0)
        {
            Pick(table.List1Weights, references[1] >> shift, plane, slice, out weight1, out offset1);
        }

        if ((used & 1) == 0)
        {
            weight0 = weight1;
            offset0 = offset1;
        }

        return new(true, denominator, weight0, weight1, offset0 * scale, offset1 * scale);
    }

    /// <summary>Works out the implicit weights of a block predicted from both lists, from the distances in time between the pictures (clause 8.4.2.3).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="references">The reference index of each list.</param>
    /// <returns>The weights.</returns>
    private static H264FullWeights ImplicitWeights(H264FullSlice slice, ReadOnlySpan<int> references)
    {
        var first = slice.ReferenceOf(0, references[0]);
        var second = slice.ReferenceOf(1, references[1]);
        var equal = new H264FullWeights(true, ImplicitDenominator, ImplicitHalf, ImplicitHalf, 0, 0);
        if (second.Order == first.Order || first.LongTerm || second.LongTerm)
        {
            return equal;
        }

        var factor = H264FullDirect.ScaleFactor(H264FullDirect.ClippedDistance(slice.CurrentOrder, first.Order), H264FullDirect.ClippedDistance(second.Order, first.Order));
        var weight1 = factor >> ImplicitShift;
        return weight1 is < ImplicitMinimum or > ImplicitMaximum ? equal : new(true, ImplicitDenominator, ImplicitTotal - weight1, weight1, 0, 0);
    }
}
