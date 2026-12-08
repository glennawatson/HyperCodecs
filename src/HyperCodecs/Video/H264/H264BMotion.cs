// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Keeps the motion of the macroblock being decoded in a B slice for both reference lists, predicts vectors, derives direct motion, and predicts the samples.</summary>
[DebuggerDisplay("H264BMotion: spatial {_spatial}")]
internal sealed class H264BMotion
{
    /// <summary>The 4x4 blocks along a macroblock side.</summary>
    private const int Side = 4;

    /// <summary>The 4x4 blocks along the side of an 8x8 group.</summary>
    private const int Half = 2;

    /// <summary>The index of the last row or column of 4x4 blocks.</summary>
    private const int Last = 3;

    /// <summary>The largest size of a motion vector difference kept for the contexts.</summary>
    private const int MaxStoredMotionVectorDifference = 255;

    /// <summary>The range of a motion vector component, in quarter samples, that counts as no motion for direct prediction.</summary>
    private const int CollocatedZeroRange = 1;

    /// <summary>The rounding of the temporal direct scale.</summary>
    private const int ScaleRound = 128;

    /// <summary>The shift of the temporal direct scale.</summary>
    private const int ScaleShift = 8;

    /// <summary>Predicts vectors for list 0.</summary>
    private readonly H264MotionPrediction _predict0 = new();

    /// <summary>Predicts vectors for list 1.</summary>
    private readonly H264MotionPrediction _predict1 = new();

    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The macroblock being decoded.</summary>
    private H264CurrentMacroblock? _macroblock;

    /// <summary>The two reference lists.</summary>
    private H264ReferenceLists _lists;

    /// <summary>Whether direct prediction works from neighbours (spatial) rather than from the co-located picture (temporal).</summary>
    private bool _spatial;

    /// <summary>Whether direct prediction works on 8x8 blocks, taking the motion of the macroblock's corners.</summary>
    private bool _inference;

    /// <summary>Predicts samples.</summary>
    private H264InterPredictor? _predictor;

    /// <summary>The reference indices and vectors spatial direct prediction found for the macroblock.</summary>
    private H264DirectBlock _spatialMotion;

    /// <summary>Whether <see cref="_spatialMotion"/> has been worked out for the macroblock.</summary>
    private bool _directReady;

    /// <summary>Gets Predicts samples.</summary>
    private H264InterPredictor Predictor => RequiredState.Value(_predictor);

    /// <summary>Gets the macroblock being decoded.</summary>
    private H264CurrentMacroblock Macroblock => RequiredState.Value(_macroblock);

    /// <summary>Gets the picture being decoded.</summary>
    private H264Picture Picture => RequiredState.Value(_picture);

    /// <summary>Points the motion at a picture and slice, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="macroblock">The macroblock being decoded.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="lists">The two reference lists.</param>
    /// <param name="predictor">Predicts samples.</param>
    /// <param name="flags">Whether direct prediction is spatial and whether it works on 8x8 blocks.</param>
    internal void Bind(H264Picture picture, H264CurrentMacroblock macroblock, int slice, H264ReferenceLists lists, H264InterPredictor predictor, H264DirectFlags flags)
    {
        _picture = picture;
        _macroblock = macroblock;
        _lists = lists;
        _predictor = predictor;
        _spatial = flags.Spatial;
        _inference = flags.Inference;
        _predict0.Bind(picture, macroblock, slice, picture.Field0);
        _predict1.Bind(picture, macroblock, slice, picture.Field1);
    }

    /// <summary>Starts a macroblock: none of its blocks has motion yet.</summary>
    internal void Begin()
    {
        _predict0.Begin();
        _predict1.Begin();
        _directReady = false;
    }

    /// <summary>Predicts the vector of a partition for a list.</summary>
    /// <param name="list">0 or 1.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The partition's reference index in that list.</param>
    /// <returns>The predicted vector.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MotionVector Predict(int list, H264Partition partition, int referenceIndex) => (list == 0 ? _predict0 : _predict1).Predict(partition, referenceIndex);

    /// <summary>Gets the motion field of a list.</summary>
    /// <param name="list">0 or 1.</param>
    /// <returns>The field.</returns>
    internal H264MotionField FieldOf(int list) => list == 0 ? Picture.Field0 : Picture.Field1;

    /// <summary>Gets the sum of the sizes of the motion vector differences of the blocks to the left of and above a partition, for the contexts of CABAC.</summary>
    /// <param name="list">0 or 1.</param>
    /// <param name="vertical">Whether to sum the vertical components.</param>
    /// <param name="partition">The partition.</param>
    /// <returns>The sum.</returns>
    internal int NeighbourMotionVectorDifference(int list, bool vertical, H264Partition partition)
    {
        var field = FieldOf(list);
        var differences = vertical ? field.MotionVectorDifferenceY : field.MotionVectorDifferenceX;
        return MotionVectorDifferenceAt(differences, partition.Column - 1, partition.Row) + MotionVectorDifferenceAt(differences, partition.Column, partition.Row - 1);
    }

    /// <summary>Gets the reference index of the block at a position for a list.</summary>
    /// <param name="list">0 or 1.</param>
    /// <param name="column">The block's column relative to the current macroblock.</param>
    /// <param name="row">The block's row relative to the current macroblock.</param>
    /// <returns>The reference index, or -1 when the block is missing, intra coded or does not use the list.</returns>
    internal int NeighbourReference(int list, int column, int row)
    {
        var address = (list == 0 ? _predict0 : _predict1).MacroblockAt(column, row);
        var group = ((((row + Side) & Last) >> 1) * Half) + (((column + Side) & Last) >> 1);
        var skip = address < 0 || ((Picture.DirectGroups[address] >> group) & 1) != 0;
        return skip ? -1 : FieldOf(list).ReferenceIndex[(address * H264Picture.GroupsPerMacroblock) + group];
    }

    /// <summary>Records the motion of a partition for a list.</summary>
    /// <param name="list">0 or 1.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The reference index.</param>
    /// <param name="motion">The vector and the vector difference that was read.</param>
    internal void Store(int list, H264Partition partition, int referenceIndex, H264StoredVector motion)
    {
        var field = FieldOf(list);
        var references = list == 0 ? _lists.List0 : _lists.List1;
        var address = Macroblock.Address;
        for (var r = partition.Row; r < partition.Row + partition.Height; r++)
        {
            for (var c = partition.Column; c < partition.Column + partition.Width; c++)
            {
                var index = (address * H264Picture.BlocksPerMacroblock) + (r * Side) + c;
                field.MotionVectorX[index] = (short)motion.Vector.X;
                field.MotionVectorY[index] = (short)motion.Vector.Y;
                field.MotionVectorDifferenceX[index] = (byte)Math.Min(Math.Abs(motion.Difference.X), MaxStoredMotionVectorDifference);
                field.MotionVectorDifferenceY[index] = (byte)Math.Min(Math.Abs(motion.Difference.Y), MaxStoredMotionVectorDifference);
                var group = (address * H264Picture.GroupsPerMacroblock) + ((r >> 1) * Half) + (c >> 1);
                field.ReferenceIndex[group] = (sbyte)referenceIndex;
                field.ReferenceUniqueIdentifier[group] = references[referenceIndex].Picture.UniqueIdentifier;
            }
        }

        (list == 0 ? _predict0 : _predict1).MarkDecoded(partition);
    }

    /// <summary>Records the reference index of a partition for a list as soon as it is read, because the indices of later partitions use it as context.</summary>
    /// <param name="list">0 or 1.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The reference index.</param>
    internal void StoreReferenceIndex(int list, H264Partition partition, int referenceIndex)
    {
        var field = FieldOf(list);
        for (var r = partition.Row; r < partition.Row + partition.Height; r++)
        {
            for (var c = partition.Column; c < partition.Column + partition.Width; c++)
            {
                field.ReferenceIndex[(Macroblock.Address * H264Picture.GroupsPerMacroblock) + ((r >> 1) * Half) + (c >> 1)] = (sbyte)referenceIndex;
            }
        }
    }

    /// <summary>Records that a partition does not use a list, so the partitions after it find it decoded but without motion.</summary>
    /// <param name="list">0 or 1.</param>
    /// <param name="partition">The partition.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void MarkAbsent(int list, H264Partition partition) => (list == 0 ? _predict0 : _predict1).MarkDecoded(partition);

    /// <summary>Derives and records the motion of an 8x8 group that uses direct prediction; the group counts as decoded once <see cref="MarkAbsent"/> is called for it.</summary>
    /// <param name="group">The group, 0 to 3.</param>
    internal void Direct(int group)
    {
        if (!_directReady)
        {
            _directReady = true;
            if (_spatial)
            {
                _spatialMotion = SpatialMotion();
            }
        }

        var firstColumn = (group & 1) * Half;
        var firstRow = (group >> 1) * Half;
        var block = default(H264DirectBlock);
        for (var r = 0; r < Half; r++)
        {
            for (var c = 0; c < Half; c++)
            {
                // With direct 8x8 inference all four blocks of the group take the motion of the group's corner block, so it is worked out once.
                if (!_inference || (r | c) == 0)
                {
                    block = DirectBlockAt(group, c, r);
                }

                WriteDirect(firstColumn + c, firstRow + r, block);
            }
        }

        WriteGroupReferences(group, block);
        Picture.DirectGroups[Macroblock.Address] |= (byte)(1 << group);
    }

    /// <summary>Predicts the samples of a partition from the motion recorded for it.</summary>
    /// <param name="partition">The partition; the motion must be the same all over it.</param>
    internal void Compensate(H264Partition partition)
    {
        var address = Macroblock.Address;
        var block = (address * H264Picture.BlocksPerMacroblock) + (partition.Row * Side) + partition.Column;
        var group = (address * H264Picture.GroupsPerMacroblock) + ((partition.Row >> 1) * Half) + (partition.Column >> 1);
        var reference0 = Picture.Field0.ReferenceIndex[group];
        var reference1 = Picture.Field1.ReferenceIndex[group];
        var first = reference0 >= 0 ? new H264ListMotion(_lists.List0[reference0], reference0, new(Picture.Field0.MotionVectorX[block], Picture.Field0.MotionVectorY[block])) : default;
        var second = reference1 >= 0 ? new H264ListMotion(_lists.List1[reference1], reference1, new(Picture.Field1.MotionVectorX[block], Picture.Field1.MotionVectorY[block])) : default;
        Predictor.Compensate(Macroblock, partition, new(first, second));
    }

    /// <summary>
    /// Predicts the whole macroblock in one piece when direct prediction gave all of it the same reference frames, reference indices and vectors. One block of
    /// 16x16 gives the same samples as four of 8x8 with the same motion, and is cheaper.
    /// </summary>
    /// <returns><see langword="true"/> when the macroblock was predicted; <see langword="false"/> when its groups move differently.</returns>
    internal bool CompensateUniform()
    {
        if (!H264MotionCompare.IsUniform(Picture, Macroblock.Address) || !H264MotionCompare.HasUniformIndices(Picture, Macroblock.Address))
        {
            return false;
        }

        Compensate(new(0, 0, Side, Side, H264MotionPrediction.Plain));
        return true;
    }

    /// <summary>Takes the smaller of two reference indices when both are valid, otherwise the other one.</summary>
    /// <param name="firstReferenceIndex">One index, -1 when missing.</param>
    /// <param name="secondReferenceIndex">The other index.</param>
    /// <returns>The index to use, -1 when both are missing.</returns>
    private static int MinPositive(int firstReferenceIndex, int secondReferenceIndex) =>
        firstReferenceIndex >= 0 && secondReferenceIndex >= 0
            ? Math.Min(firstReferenceIndex, secondReferenceIndex)
            : Math.Max(firstReferenceIndex, secondReferenceIndex);

    /// <summary>Takes a vector component away from zero when it is out of the range that direct prediction treats as still.</summary>
    /// <param name="vector">The vector.</param>
    /// <returns><see langword="true"/> when both components are within one quarter sample of zero.</returns>
    private static bool IsStill(MotionVector vector) => Math.Abs(vector.X) <= CollocatedZeroRange && Math.Abs(vector.Y) <= CollocatedZeroRange;

    /// <summary>Gets the stored size of the motion vector difference of the block at a position.</summary>
    /// <param name="differences">The stored sizes of one component.</param>
    /// <param name="column">The block's column relative to the current macroblock.</param>
    /// <param name="row">The block's row relative to the current macroblock.</param>
    /// <returns>The size, 0 when the block is not available.</returns>
    private int MotionVectorDifferenceAt(byte[] differences, int column, int row)
    {
        var address = _predict0.MacroblockAt(column, row);
        return address < 0 ? 0 : differences[(address * H264Picture.BlocksPerMacroblock) + (((row + Side) & Last) * Side) + ((column + Side) & Last)];
    }

    /// <summary>Works out the reference indices and vectors spatial direct prediction gives the whole macroblock (clause 8.4.1.2.2).</summary>
    /// <returns>The motion; blocks later zero the vectors where the co-located block is still.</returns>
    private H264DirectBlock SpatialMotion()
    {
        var around0 = _predict0.NeighbourReferences();
        var around1 = _predict1.NeighbourReferences();
        var reference0 = MinPositive(around0.A, MinPositive(around0.B, around0.C));
        var reference1 = MinPositive(around1.A, MinPositive(around1.B, around1.C));
        if (reference0 < 0 && reference1 < 0)
        {
            return new(0, 0, default, default);
        }

        var whole = new H264Partition(0, 0, Side, Side, H264MotionPrediction.Plain);
        var vector0 = reference0 >= 0 ? _predict0.Predict(whole, reference0) : default;
        var vector1 = reference1 >= 0 ? _predict1.Predict(whole, reference1) : default;
        return new(reference0, reference1, vector0, vector1);
    }

    /// <summary>Works out the motion direct prediction gives a 4x4 block of an 8x8 group.</summary>
    /// <param name="group">The group, 0 to 3.</param>
    /// <param name="groupColumn">The block's column within the group.</param>
    /// <param name="groupRow">The block's row within the group.</param>
    /// <returns>The motion.</returns>
    private H264DirectBlock DirectBlockAt(int group, int groupColumn, int groupRow)
    {
        var column = _inference ? (group & 1) * Last : ((group & 1) * Half) + groupColumn;
        var row = _inference ? (group >> 1) * Last : ((group >> 1) * Half) + groupRow;
        var collocated = Colocated(column, row);
        return _spatial ? SpatialBlock(collocated) : TemporalBlock(collocated);
    }

    /// <summary>Gives the motion of a block under spatial direct prediction.</summary>
    /// <param name="collocated">The co-located block.</param>
    /// <returns>The motion.</returns>
    private H264DirectBlock SpatialBlock(H264CollocatedBlock collocated)
    {
        var still = !_lists.List1[0].IsLongTerm && !collocated.Intra && collocated.ReferenceIndex == 0 && IsStill(collocated.Vector);
        var motion = _spatialMotion;
        var vector0 = motion.Reference0 < 0 || (motion.Reference0 == 0 && still) ? default : motion.MotionVector0;
        var vector1 = motion.Reference1 < 0 || (motion.Reference1 == 0 && still) ? default : motion.MotionVector1;
        return new(motion.Reference0, motion.Reference1, vector0, vector1);
    }

    /// <summary>Gives the motion of a block under temporal direct prediction (clause 8.4.1.2.3).</summary>
    /// <param name="collocated">The co-located block.</param>
    /// <returns>The motion.</returns>
    private H264DirectBlock TemporalBlock(H264CollocatedBlock collocated)
    {
        var reference0 = collocated.Intra ? 0 : MapToList0(collocated.ReferenceUniqueIdentifier);
        var vector = collocated.Intra ? default : collocated.Vector;
        var first = _lists.List0[reference0];
        var second = _lists.List1[0];
        if (first.IsLongTerm || second.PictureOrderCount == first.PictureOrderCount)
        {
            return new(reference0, 0, vector, default);
        }

        var factor = H264InterPredictor.DistanceScaleFactor(Picture.PictureOrderCount, first.PictureOrderCount, second.PictureOrderCount);
        var scaled = new MotionVector(((factor * vector.X) + ScaleRound) >> ScaleShift, ((factor * vector.Y) + ScaleRound) >> ScaleShift);
        return new(reference0, 0, scaled, new(scaled.X - vector.X, scaled.Y - vector.Y));
    }

    /// <summary>Finds the lowest index in list 0 of the frame a co-located block referred to.</summary>
    /// <param name="uniqueIdentifier">The frame's identity.</param>
    /// <returns>The index; 0 when the frame is not in the list.</returns>
    private int MapToList0(int uniqueIdentifier)
    {
        for (var index = 0; index < _lists.List0.Length; index++)
        {
            if (_lists.List0[index].Picture.UniqueIdentifier == uniqueIdentifier)
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>Looks up the motion of the co-located block in the first picture of list 1.</summary>
    /// <param name="column">The block's column in the macroblock.</param>
    /// <param name="row">The block's row in the macroblock.</param>
    /// <returns>The co-located block's motion.</returns>
    private H264CollocatedBlock Colocated(int column, int row)
    {
        var collocated = _lists.List1[0].Picture;
        collocated.WaitForDecodedRow(Macroblock.Y, Predictor.Tokens);
        var address = Macroblock.Address;
        var group = (address * H264Picture.GroupsPerMacroblock) + ((row >> 1) * Half) + (column >> 1);
        var block = (address * H264Picture.BlocksPerMacroblock) + (row * Side) + column;
        if (collocated.Kinds[address] != H264MacroblockKind.Inter)
        {
            return new(true, -1, -1, default);
        }

        // A decoded inter macroblock predicts from at least one list, so list 1 is used when list 0 is not.
        var field = collocated.Field0.ReferenceIndex[group] >= 0 ? collocated.Field0 : collocated.Field1;
        return new(false, field.ReferenceIndex[group], field.ReferenceUniqueIdentifier[group], new(field.MotionVectorX[block], field.MotionVectorY[block]));
    }

    /// <summary>Records the vectors direct prediction gave a 4x4 block.</summary>
    /// <param name="column">The block's column in the macroblock.</param>
    /// <param name="row">The block's row in the macroblock.</param>
    /// <param name="block">The motion.</param>
    private void WriteDirect(int column, int row, H264DirectBlock block)
    {
        var index = (Macroblock.Address * H264Picture.BlocksPerMacroblock) + (row * Side) + column;
        Picture.Field0.MotionVectorX[index] = (short)block.MotionVector0.X;
        Picture.Field0.MotionVectorY[index] = (short)block.MotionVector0.Y;
        Picture.Field1.MotionVectorX[index] = (short)block.MotionVector1.X;
        Picture.Field1.MotionVectorY[index] = (short)block.MotionVector1.Y;
    }

    /// <summary>Records the reference indices direct prediction gave an 8x8 group.</summary>
    /// <param name="group">The group.</param>
    /// <param name="block">The motion of the group's last block, which has the group's references.</param>
    private void WriteGroupReferences(int group, H264DirectBlock block)
    {
        var index = (Macroblock.Address * H264Picture.GroupsPerMacroblock) + group;
        Picture.Field0.ReferenceIndex[index] = (sbyte)block.Reference0;
        Picture.Field0.ReferenceUniqueIdentifier[index] = block.Reference0 >= 0 ? _lists.List0[block.Reference0].Picture.UniqueIdentifier : H264Picture.NoReference;
        Picture.Field1.ReferenceIndex[index] = (sbyte)block.Reference1;
        Picture.Field1.ReferenceUniqueIdentifier[index] = block.Reference1 >= 0 ? _lists.List1[block.Reference1].Picture.UniqueIdentifier : H264Picture.NoReference;
    }
}
