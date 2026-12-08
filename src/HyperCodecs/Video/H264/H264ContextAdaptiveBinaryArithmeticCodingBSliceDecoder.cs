// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Reads the macroblocks of B slices coded with CABAC and has them reconstructed.</summary>
[DebuggerDisplay("H264CabacBSliceDecoder")]
internal sealed class H264ContextAdaptiveBinaryArithmeticCodingBSliceDecoder : IH264ContextAdaptiveBinaryArithmeticCodingMacroblocks
{
    /// <summary>The partitions of a 16x8 or 8x16 macroblock.</summary>
    private const int TwoPartitions = 2;

    /// <summary>The 8x8 partitions of a macroblock.</summary>
    private const int Groups = 4;

    /// <summary>The reference lists B slices use.</summary>
    private const int Lists = 2;

    /// <summary>The weighted_bipred_idc value that sends weights.</summary>
    private const int ExplicitWeights = 1;

    /// <summary>The weighted_bipred_idc value that works weights out from picture order counts.</summary>
    private const int ImplicitWeights = 2;

    /// <summary>The first context of the rest of mb_type for an intra macroblock in a B slice.</summary>
    private const int IntraBase = 32;

    /// <summary>Makes the samples of the macroblocks.</summary>
    private readonly H264IntraReconstructor _reconstructor = new();

    /// <summary>Reads the parts of macroblocks that intra and inter macroblocks share.</summary>
    private readonly H264ContextAdaptiveBinaryArithmeticCodingIntraSliceDecoder _intra = new();

    /// <summary>The macroblock being decoded.</summary>
    private readonly H264CurrentMacroblock _macroblock;

    /// <summary>The state of each context.</summary>
    private readonly byte[] _contexts;

    /// <summary>Keeps the motion of the macroblock being decoded.</summary>
    private readonly H264BMotion _motion = new();

    /// <summary>Predicts the samples of inter blocks.</summary>
    private readonly H264InterPredictor _predictor;

    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The two reference lists.</summary>
    private H264ReferenceLists _lists;

    /// <summary>The number of the slice being decoded.</summary>
    private int _slice;

    /// <summary>Whether direct prediction works on 8x8 blocks.</summary>
    private bool _inference;

    /// <summary>The slice's cabac_init_idc.</summary>
    private int _initialisationIndicator;

    /// <summary>The quantiser the slice starts from.</summary>
    private int _startQuantiser;

    /// <summary>Whether every partition of the macroblock being decoded is at least 8x8, so it may use the 8x8 transform.</summary>
    private bool _allow8x8;

    /// <summary>Initializes a new instance of the <see cref="H264ContextAdaptiveBinaryArithmeticCodingBSliceDecoder"/> class.</summary>
    /// <param name="work">The decoder's working memory.</param>
    internal H264ContextAdaptiveBinaryArithmeticCodingBSliceDecoder(H264SliceWork work)
    {
        _macroblock = work.Macroblock;
        _contexts = work.Contexts;
        _predictor = new(work);
    }

    /// <summary>Gets the picture being decoded.</summary>
    private H264Picture Picture => RequiredState.Value(_picture);

    /// <summary>Points the decoder at a B slice, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture to decode into.</param>
    /// <param name="sets">The sequence and picture parameter sets.</param>
    /// <param name="scale">The level scale factors.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="header">The slice header, which gives the starting quantiser, the context table, the weights and the direct mode.</param>
    /// <param name="lists">The two reference lists.</param>
    internal void Bind(H264Picture picture, H264SliceSets sets, H264LevelScale scale, int slice, H264SliceHeader header, H264ReferenceLists lists)
    {
        var (sequenceParameterSet, pictureParameterSet) = sets;
        _startQuantiser = pictureParameterSet.PictureInitialisationQuantiser + header.Tail.QuantiserDelta;
        _picture = picture;
        _lists = lists;
        _inference = sequenceParameterSet.Direct8x8Inference;
        _reconstructor.Bind(picture, pictureParameterSet, scale);
        _intra.Bind(picture, pictureParameterSet, scale, slice, _startQuantiser, _macroblock, _contexts);
        _slice = slice;
        _initialisationIndicator = header.Tail.ContextAdaptiveBinaryArithmeticCodingInitialisationIndicator;
        var mode = pictureParameterSet.WeightedBidirectionalPredictionIndicator switch
        {
            ExplicitWeights => H264InterPredictor.Explicit,
            ImplicitWeights => H264InterPredictor.Implicit,
            _ => H264InterPredictor.Unweighted,
        };
        _predictor.Bind(picture, mode, header.References.Weights);
        _motion.Bind(picture, _macroblock, slice, lists, _predictor, new(header.References.DirectSpatialMotionVectorPrediction, sequenceParameterSet.Direct8x8Inference));
    }

    /// <summary>Decodes the macroblocks of a slice.</summary>
    /// <param name="rawByteSequencePayload">The payload of the slice's NAL unit.</param>
    /// <param name="dataBit">The bit index where the slice data starts (before the alignment bits).</param>
    /// <param name="firstMacroblock">The address of the slice's first macroblock.</param>
    /// <exception cref="InvalidDataException">The slice data is damaged.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Decode(ReadOnlySpan<byte> rawByteSequencePayload, long dataBit, int firstMacroblock) =>
        H264ContextAdaptiveBinaryArithmeticCodingSliceLoop.Run(this, Picture, new(_contexts, false, _initialisationIndicator, _startQuantiser), rawByteSequencePayload, dataBit, firstMacroblock);

    /// <summary>Gets a partition of a macroblock with one or two partitions.</summary>
    /// <param name="type">The mb_type, 1 to 21.</param>
    /// <param name="index">The partition's number.</param>
    /// <returns>The partition.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static H264Partition PartitionOf(int type, int index) => H264PartitionGeometry.Macroblock(H264BTypes.ShapeOf(type), index);

    /// <summary>Sets up the macroblock being decoded as an inter macroblock with no motion yet.</summary>
    /// <param name="address">The macroblock's address.</param>
    private void BeginInter(int address)
    {
        H264InterMacroblock.BeginContextAdaptiveBinaryArithmeticCoding(_macroblock, Picture, _slice, address);
        _allow8x8 = true;
        _motion.Begin();
    }

    /// <summary>Reads and reconstructs one macroblock.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="rawByteSequencePayload">The slice's payload, for macroblocks of raw samples.</param>
    /// <param name="address">The macroblock's address.</param>
    void IH264ContextAdaptiveBinaryArithmeticCodingMacroblocks.DecodeMacroblock(ref CabacEngine engine, ReadOnlySpan<byte> rawByteSequencePayload, int address)
    {
        BeginInter(address);
        var left = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Left(Picture, _macroblock, _slice);
        var top = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Top(Picture, _macroblock, _slice);
        if (H264ContextAdaptiveBinaryArithmeticCodingInter.ReadSkipB(ref engine, Picture, left, top))
        {
            Picture.Skipped[address] = true;
            Picture.DirectOnly[address] = true;
            H264BDirect.Predict(_motion, _inference);
            Picture.Quantiser[address] = (sbyte)_intra.Quantiser;
            _intra.PreviousHadQuantiserDelta = false;
            return;
        }

        var type = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadBMacroblockType(ref engine, Picture, left, top);
        if (type == H264ContextAdaptiveBinaryArithmeticCodingInter.IntraType)
        {
            _intra.DecodeIntraInInterSlice(ref engine, rawByteSequencePayload, address, IntraBase);
            return;
        }

        ReadMotion(ref engine, type);
        _intra.ReadInterResidual(ref engine, _allow8x8);
        if (_macroblock.CodedBlockPatternLuma != 0 || _macroblock.CodedBlockPatternChroma != 0)
        {
            _reconstructor.AddInterResidual(_macroblock, _intra.Quantiser);
        }
    }

    /// <summary>Reads the motion of an inter macroblock of a given type and predicts its samples.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="type">The mb_type, 0 to 22.</param>
    private void ReadMotion(ref CabacEngine engine, int type)
    {
        if (type == H264BTypes.Direct16x16)
        {
            Picture.DirectOnly[_macroblock.Address] = true;
            _allow8x8 = _inference;
            H264BDirect.Predict(_motion, _inference);
        }
        else if (type == H264BTypes.Partitions8x8)
        {
            ReadSubMacroblocks(ref engine);
        }
        else
        {
            ReadPartitions(ref engine, type);
        }
    }

    /// <summary>Reads the reference indices and motion vectors of a macroblock with one or two partitions.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="type">The mb_type, 1 to 21.</param>
    private void ReadPartitions(ref CabacEngine engine, int type)
    {
        var count = H264BTypes.HasTwoPartitions(type) ? TwoPartitions : 1;
        Span<int> referenceIndex = stackalloc int[Lists * TwoPartitions];
        referenceIndex.Fill(-1);
        for (var list = 0; list < Lists; list++)
        {
            for (var index = 0; index < count; index++)
            {
                if ((H264BTypes.ModeOf(type, index) & (1 << list)) != 0)
                {
                    var partition = PartitionOf(type, index);
                    referenceIndex[(list * TwoPartitions) + index] = ReadReferenceIndex(ref engine, list, partition);
                    _motion.StoreReferenceIndex(list, partition, referenceIndex[(list * TwoPartitions) + index]);
                }
            }
        }

        for (var list = 0; list < Lists; list++)
        {
            for (var index = 0; index < count; index++)
            {
                var partition = PartitionOf(type, index);
                var reference = referenceIndex[(list * TwoPartitions) + index];
                if (reference >= 0)
                {
                    ReadVector(ref engine, list, partition, reference);
                }
                else
                {
                    _motion.MarkAbsent(list, partition);
                }
            }
        }

        for (var index = 0; index < count; index++)
        {
            _motion.Compensate(PartitionOf(type, index));
        }
    }

    /// <summary>Reads the reference indices and motion vectors of a macroblock of four 8x8 partitions.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    private void ReadSubMacroblocks(ref CabacEngine engine)
    {
        Span<int> subTypes = stackalloc int[Groups];
        ReadSubTypes(ref engine, subTypes);
        Span<int> referenceIndex = stackalloc int[Lists * Groups];
        referenceIndex.Fill(-1);
        for (var list = 0; list < Lists; list++)
        {
            for (var group = 0; group < Groups; group++)
            {
                referenceIndex[(list * Groups) + group] = ReadGroupReferenceIndex(ref engine, list, group, subTypes[group]);
            }
        }

        for (var list = 0; list < Lists; list++)
        {
            for (var group = 0; group < Groups; group++)
            {
                ReadGroupVectors(ref engine, list, group, subTypes[group], referenceIndex[(list * Groups) + group]);
            }
        }

        for (var group = 0; group < Groups; group++)
        {
            H264BDirect.CompensateGroup(_motion, group, subTypes[group], _inference);
        }
    }

    /// <summary>Reads the reference index of an 8x8 group for a list, if the group's sub_mb_type uses the list.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="list">0 or 1.</param>
    /// <param name="group">The group, 0 to 3.</param>
    /// <param name="subType">The group's sub_mb_type.</param>
    /// <returns>The reference index, or -1 when the group does not use the list.</returns>
    private int ReadGroupReferenceIndex(ref CabacEngine engine, int list, int group, int subType)
    {
        if ((H264BTypes.SubModeOf(subType) & (1 << list)) == 0)
        {
            return -1;
        }

        var whole = H264PartitionGeometry.Group(group);
        var reference = ReadReferenceIndex(ref engine, list, whole);
        _motion.StoreReferenceIndex(list, whole, reference);
        return reference;
    }

    /// <summary>Reads the four sub_mb_types, works out whether the 8x8 transform is still allowed, and derives the motion of the direct groups.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="subTypes">Receives the four sub_mb_types.</param>
    private void ReadSubTypes(ref CabacEngine engine, scoped Span<int> subTypes)
    {
        for (var group = 0; group < Groups; group++)
        {
            var subType = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadBSubType(ref engine);
            subTypes[group] = subType;
            _allow8x8 &= subType == H264BTypes.SubDirect ? _inference : H264BTypes.SubShapeOf(subType) == 0;
            if (subType != H264BTypes.SubDirect)
            {
                continue;
            }

            _motion.Direct(group);
        }
    }

    /// <summary>Reads the motion vectors of the sub-partitions of an 8x8 group for one list.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="list">0 or 1.</param>
    /// <param name="group">The group, 0 to 3.</param>
    /// <param name="subType">The group's sub_mb_type.</param>
    /// <param name="reference">The group's reference index for the list, or -1 when it does not use the list.</param>
    private void ReadGroupVectors(ref CabacEngine engine, int list, int group, int subType, int reference)
    {
        if (reference < 0)
        {
            _motion.MarkAbsent(list, H264PartitionGeometry.Group(group));
            return;
        }

        var shape = H264BTypes.SubShapeOf(subType);
        for (var part = 0; part < H264PartitionGeometry.SubPartitionCount(shape); part++)
        {
            ReadVector(ref engine, list, H264PartitionGeometry.InGroup(group, shape, part), reference);
        }
    }

    /// <summary>Reads ref_idx for a list, or gives 0 when the list has one frame.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="list">0 or 1.</param>
    /// <param name="partition">The partition.</param>
    /// <returns>The reference index.</returns>
    /// <exception cref="InvalidDataException">The index names a frame that is not in the list.</exception>
    private int ReadReferenceIndex(ref CabacEngine engine, int list, H264Partition partition)
    {
        var count = list == 0 ? _lists.List0.Length : _lists.List1.Length;
        var increment = H264ContextAdaptiveBinaryArithmeticCodingInter.ReferenceIndexIncrement(
            _motion.NeighbourReference(list, partition.Column - 1, partition.Row),
            _motion.NeighbourReference(list, partition.Column, partition.Row - 1));
        var index = count == 1 ? 0 : H264ContextAdaptiveBinaryArithmeticCodingInter.ReadReferenceIndex(ref engine, increment);
        return index < count ? index : throw new InvalidDataException("An H.264 reference index is not valid.");
    }

    /// <summary>Reads a motion vector difference for a list, adds it to the prediction, and records the result.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="list">0 or 1.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="reference">The partition's reference index for the list.</param>
    private void ReadVector(ref CabacEngine engine, int list, H264Partition partition, int reference)
    {
        var predicted = _motion.Predict(list, partition, reference);
        var differenceX = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadMotionVectorDifference(ref engine, false, _motion.NeighbourMotionVectorDifference(list, false, partition));
        var differenceY = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadMotionVectorDifference(ref engine, true, _motion.NeighbourMotionVectorDifference(list, true, partition));
        var difference = new MotionVector(differenceX, differenceY);
        _motion.Store(list, partition, reference, new(new(predicted.X + differenceX, predicted.Y + differenceY), difference));
    }
}
