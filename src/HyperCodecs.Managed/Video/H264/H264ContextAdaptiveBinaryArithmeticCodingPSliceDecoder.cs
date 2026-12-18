// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Reads the macroblocks of P slices coded with CABAC and has them reconstructed.</summary>
[DebuggerDisplay("H264CabacPSliceDecoder")]
internal sealed class H264ContextAdaptiveBinaryArithmeticCodingPSliceDecoder : IH264ContextAdaptiveBinaryArithmeticCodingMacroblocks
{
    /// <summary>The 4x4 blocks along a macroblock side.</summary>
    private const int Side = 4;

    /// <summary>The 4x4 blocks along the side of an 8x8 partition.</summary>
    private const int Half = 2;

    /// <summary>The partitions of a 16x8 or 8x16 macroblock.</summary>
    private const int TwoPartitions = 2;

    /// <summary>The 8x8 partitions of a macroblock.</summary>
    private const int Groups = 4;

    /// <summary>The first context of the rest of mb_type for an intra macroblock in a P slice.</summary>
    private const int PIntraBase = 17;

    /// <summary>Predicts the samples of inter blocks.</summary>
    private readonly H264InterPredictor _predictor;

    /// <summary>Makes the samples of the macroblocks.</summary>
    private readonly H264IntraReconstructor _reconstructor = new();

    /// <summary>Reads the parts of macroblocks that intra and inter macroblocks share.</summary>
    private readonly H264ContextAdaptiveBinaryArithmeticCodingIntraSliceDecoder _intra = new();

    /// <summary>The macroblock being decoded.</summary>
    private readonly H264CurrentMacroblock _macroblock;

    /// <summary>The state of each context.</summary>
    private readonly byte[] _contexts;

    /// <summary>Predicts motion vectors for the macroblock being decoded.</summary>
    private readonly H264MotionPrediction _motion = new();

    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The frames the slice predicts from, by reference index.</summary>
    private H264ReferencePicture[]? _references;

    /// <summary>The number of the slice being decoded.</summary>
    private int _slice;

    /// <summary>The slice's cabac_init_idc.</summary>
    private int _initialisationIndicator;

    /// <summary>The quantiser the slice starts from.</summary>
    private int _startQuantiser;

    /// <summary>Whether every partition of the macroblock being decoded is at least 8x8, so it may use the 8x8 transform.</summary>
    private bool _allow8x8;

    /// <summary>Initializes a new instance of the <see cref="H264ContextAdaptiveBinaryArithmeticCodingPSliceDecoder"/> class.</summary>
    /// <param name="work">The decoder's working memory.</param>
    internal H264ContextAdaptiveBinaryArithmeticCodingPSliceDecoder(H264SliceWork work)
    {
        _macroblock = work.Macroblock;
        _contexts = work.Contexts;
        _predictor = new(work);
    }

    /// <summary>Gets the frames the slice predicts from, by reference index.</summary>
    private H264ReferencePicture[] References => RequiredState.Value(_references);

    /// <summary>Gets the picture being decoded.</summary>
    private H264Picture Picture => RequiredState.Value(_picture);

    /// <summary>Points the decoder at a P slice, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture to decode into.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="scale">The level scale factors.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="header">The slice header, which gives the starting quantiser, the context table and the weights.</param>
    /// <param name="references">Reference list 0.</param>
    internal void Bind(H264Picture picture, H264PictureParameterSet pictureParameterSet, H264LevelScale scale, int slice, H264SliceHeader header, H264ReferencePicture[] references)
    {
        _startQuantiser = pictureParameterSet.PictureInitialisationQuantiser + header.Tail.QuantiserDelta;
        _picture = picture;
        _references = references;
        _predictor.Bind(picture, pictureParameterSet.WeightedPrediction ? H264InterPredictor.Explicit : H264InterPredictor.Unweighted, header.References.Weights);
        _reconstructor.Bind(picture, pictureParameterSet, scale);
        _intra.Bind(picture, pictureParameterSet, scale, slice, _startQuantiser, _macroblock, _contexts);
        _slice = slice;
        _initialisationIndicator = header.Tail.ContextAdaptiveBinaryArithmeticCodingInitialisationIndicator;
        _motion.Bind(picture, _macroblock, slice, picture.Field0);
    }

    /// <summary>Decodes the macroblocks of a slice.</summary>
    /// <param name="rawByteSequencePayload">The payload of the slice's NAL unit.</param>
    /// <param name="dataBit">The bit index where the slice data starts (before the alignment bits).</param>
    /// <param name="firstMacroblock">The address of the slice's first macroblock.</param>
    /// <exception cref="InvalidDataException">The slice data is damaged.</exception>
    /// <exception cref="NotSupportedException">The slice uses a feature this decoder does not read.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Decode(ReadOnlySpan<byte> rawByteSequencePayload, long dataBit, int firstMacroblock) =>
        H264ContextAdaptiveBinaryArithmeticCodingSliceLoop.Run(this, Picture, new(_contexts, false, _initialisationIndicator, _startQuantiser), rawByteSequencePayload, dataBit, firstMacroblock);

    /// <summary>Reads and reconstructs one macroblock.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="rawByteSequencePayload">The slice's payload, for macroblocks of raw samples.</param>
    /// <param name="address">The macroblock's address.</param>
    void IH264ContextAdaptiveBinaryArithmeticCodingMacroblocks.DecodeMacroblock(ref CabacEngine engine, ReadOnlySpan<byte> rawByteSequencePayload, int address)
    {
        BeginInter(address);
        var left = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Left(Picture, _macroblock, _slice);
        var top = H264ContextAdaptiveBinaryArithmeticCodingNeighbours.Top(Picture, _macroblock, _slice);
        if (H264ContextAdaptiveBinaryArithmeticCodingInter.ReadSkip(ref engine, Picture, left, top))
        {
            SkipMacroblock(address);
            return;
        }

        var type = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadMacroblockType(ref engine);
        if (type == H264ContextAdaptiveBinaryArithmeticCodingInter.IntraType)
        {
            _intra.DecodeIntraInInterSlice(ref engine, rawByteSequencePayload, address, PIntraBase);
            return;
        }

        if (type == H264ContextAdaptiveBinaryArithmeticCodingInter.Type8x8)
        {
            ReadSubMacroblocks(ref engine);
        }
        else
        {
            ReadPartitions(ref engine, type);
        }

        _intra.ReadInterResidual(ref engine, _allow8x8);
        if (_macroblock.CodedBlockPatternLuma != 0 || _macroblock.CodedBlockPatternChroma != 0)
        {
            _reconstructor.AddInterResidual(_macroblock, _intra.Quantiser);
        }
    }

    /// <summary>Sets up the macroblock being decoded as an inter macroblock with no motion yet.</summary>
    /// <param name="address">The macroblock's address.</param>
    private void BeginInter(int address)
    {
        H264InterMacroblock.BeginContextAdaptiveBinaryArithmeticCoding(_macroblock, Picture, _slice, address);
        _allow8x8 = true;
        _motion.Begin();
    }

    /// <summary>Reconstructs a P_Skip macroblock: the prediction from the first reference with the predicted vector.</summary>
    /// <param name="address">The macroblock's address.</param>
    private void SkipMacroblock(int address)
    {
        Picture.Skipped[address] = true;
        var whole = H264PartitionGeometry.Macroblock(H264BTypes.Shape16x16, 0);
        var vector = _motion.Skip();
        SetMotion(whole, 0, vector, default);
        Compensate(whole, 0, vector);
        Picture.Quantiser[address] = (sbyte)_intra.Quantiser;
        _intra.PreviousHadQuantiserDelta = false;
    }

    /// <summary>Reads the reference indices and motion vectors of a 16x16, 16x8 or 8x16 macroblock.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="type">The mb_type, 0 to 2.</param>
    private void ReadPartitions(ref CabacEngine engine, int type)
    {
        var count = type == H264ContextAdaptiveBinaryArithmeticCodingInter.Type16x16 ? 1 : TwoPartitions;
        Span<int> referenceIndex = stackalloc int[TwoPartitions];
        for (var index = 0; index < count; index++)
        {
            var partition = H264PartitionGeometry.Macroblock(type, index);
            referenceIndex[index] = ReadReferenceIndex(ref engine, partition);
            StoreReferenceIndex(partition, referenceIndex[index]);
        }

        for (var index = 0; index < count; index++)
        {
            ReadVector(ref engine, H264PartitionGeometry.Macroblock(type, index), referenceIndex[index]);
        }
    }

    /// <summary>Reads the reference indices and motion vectors of a macroblock of four 8x8 partitions.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    private void ReadSubMacroblocks(ref CabacEngine engine)
    {
        Span<int> subTypes = stackalloc int[Groups];
        Span<int> referenceIndex = stackalloc int[Groups];
        for (var group = 0; group < Groups; group++)
        {
            subTypes[group] = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadSubType(ref engine);
            _allow8x8 &= subTypes[group] == 0;
        }

        for (var group = 0; group < Groups; group++)
        {
            var whole = H264PartitionGeometry.Group(group);
            referenceIndex[group] = ReadReferenceIndex(ref engine, whole);
            StoreReferenceIndex(whole, referenceIndex[group]);
        }

        for (var group = 0; group < Groups; group++)
        {
            for (var part = 0; part < H264PartitionGeometry.SubPartitionCount(subTypes[group]); part++)
            {
                ReadVector(ref engine, H264PartitionGeometry.InGroup(group, subTypes[group], part), referenceIndex[group]);
            }
        }
    }

    /// <summary>Reads ref_idx_l0 of a partition, or gives 0 when the slice has one reference.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="partition">The partition.</param>
    /// <returns>The reference index.</returns>
    /// <exception cref="InvalidDataException">The index names a frame that is not in the list.</exception>
    private int ReadReferenceIndex(ref CabacEngine engine, H264Partition partition)
    {
        if (References.Length == 1)
        {
            return 0;
        }

        var increment = H264ContextAdaptiveBinaryArithmeticCodingInter.ReferenceIndexIncrement(
            NeighbourReferenceIndex(partition.Column - 1, partition.Row),
            NeighbourReferenceIndex(partition.Column, partition.Row - 1));
        var index = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadReferenceIndex(ref engine, increment);
        return index < References.Length ? index : throw new InvalidDataException("An H.264 reference index is not valid.");
    }

    /// <summary>Gets the reference index of the block at a position, or -1 when it is not available or not inter coded.</summary>
    /// <param name="column">The block's column relative to the current macroblock.</param>
    /// <param name="row">The block's row relative to the current macroblock.</param>
    /// <returns>The reference index.</returns>
    private int NeighbourReferenceIndex(int column, int row)
    {
        var address = _motion.MacroblockAt(column, row);
        var group = ((((row + Side) & (Side - 1)) >> 1) * Half) + (((column + Side) & (Side - 1)) >> 1);
        return address < 0 ? -1 : Picture.ReferenceIndex[(address * H264Picture.GroupsPerMacroblock) + group];
    }

    /// <summary>Records the reference index of a partition as soon as it is read, because the indices of later partitions use it as context.</summary>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The reference index.</param>
    private void StoreReferenceIndex(H264Partition partition, int referenceIndex)
    {
        for (var r = partition.Row; r < partition.Row + partition.Height; r++)
        {
            for (var c = partition.Column; c < partition.Column + partition.Width; c++)
            {
                Picture.ReferenceIndex[(_macroblock.Address * H264Picture.GroupsPerMacroblock) + ((r >> 1) * Half) + (c >> 1)] = (sbyte)referenceIndex;
            }
        }
    }

    /// <summary>Reads a motion vector difference, adds it to the prediction, and predicts the samples.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The partition's reference index.</param>
    private void ReadVector(ref CabacEngine engine, H264Partition partition, int referenceIndex)
    {
        var predicted = _motion.Predict(partition, referenceIndex);
        var differenceX = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadMotionVectorDifference(ref engine, false, NeighbourMotionVectorDifference(Picture.MotionVectorDifferenceX, partition));
        var differenceY = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadMotionVectorDifference(ref engine, true, NeighbourMotionVectorDifference(Picture.MotionVectorDifferenceY, partition));
        var vector = new MotionVector(predicted.X + differenceX, predicted.Y + differenceY);
        SetMotion(partition, referenceIndex, vector, new(differenceX, differenceY));
        Compensate(partition, referenceIndex, vector);
    }

    /// <summary>Adds the sizes of the motion vector differences of the blocks to the left of and above a partition.</summary>
    /// <param name="differences">The stored sizes of one component.</param>
    /// <param name="partition">The partition.</param>
    /// <returns>The sum.</returns>
    private int NeighbourMotionVectorDifference(byte[] differences, H264Partition partition) =>
        MotionVectorDifferenceAt(differences, partition.Column - 1, partition.Row) + MotionVectorDifferenceAt(differences, partition.Column, partition.Row - 1);

    /// <summary>Gets the stored size of the motion vector difference of the block at a position.</summary>
    /// <param name="differences">The stored sizes of one component.</param>
    /// <param name="column">The block's column relative to the current macroblock.</param>
    /// <param name="row">The block's row relative to the current macroblock.</param>
    /// <returns>The size, 0 when the block is not available.</returns>
    private int MotionVectorDifferenceAt(byte[] differences, int column, int row)
    {
        var address = _motion.MacroblockAt(column, row);
        return address < 0 ? 0 : differences[(address * H264Picture.BlocksPerMacroblock) + (((row + Side) & (Side - 1)) * Side) + ((column + Side) & (Side - 1))];
    }

    /// <summary>Records the motion of a partition so the partitions and macroblocks that follow can predict from it.</summary>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The reference index.</param>
    /// <param name="vector">The motion vector.</param>
    /// <param name="difference">The motion vector difference that was read.</param>
    private void SetMotion(H264Partition partition, int referenceIndex, MotionVector vector, MotionVector difference)
    {
        H264PMotionStore.Store(Picture, _macroblock.Address, partition, referenceIndex, References[referenceIndex].Picture.UniqueIdentifier, vector);
        H264PMotionStore.StoreDifference(Picture, _macroblock.Address, partition, difference);
        _motion.MarkDecoded(partition);
    }

    /// <summary>Predicts the samples of a partition from its reference frame.</summary>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The reference index.</param>
    /// <param name="vector">The motion vector.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Compensate(H264Partition partition, int referenceIndex, MotionVector vector) =>
        _predictor.Compensate(_macroblock, partition, new(new(References[referenceIndex], referenceIndex, vector), default));
}
