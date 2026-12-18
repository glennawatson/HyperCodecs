// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the macroblocks of P slices coded with CAVLC and has them reconstructed.</summary>
[DebuggerDisplay("H264PSliceDecoder")]
internal sealed class H264PSliceDecoder : IH264ContextAdaptiveVariableLengthCodingMacroblocks
{
    /// <summary>The first mb_type of the intra macroblocks in a P slice.</summary>
    private const int IntraOffset = 5;

    /// <summary>The mb_type of a macroblock of four 8x8 partitions.</summary>
    private const int Partitions8x8 = 3;

    /// <summary>The mb_type of a macroblock of four 8x8 partitions that all use the first reference.</summary>
    private const int Partitions8x8FirstReference = 4;

    /// <summary>The largest sub_mb_type.</summary>
    private const int MaxSubType = 3;

    /// <summary>The partitions of a 16x8 or 8x16 macroblock.</summary>
    private const int TwoPartitions = 2;

    /// <summary>The 8x8 partitions of a macroblock.</summary>
    private const int Groups = 4;

    /// <summary>Predicts the samples of inter blocks.</summary>
    private readonly H264InterPredictor _predictor;

    /// <summary>Makes the samples of the macroblocks.</summary>
    private readonly H264IntraReconstructor _reconstructor = new();

    /// <summary>Reads the intra macroblocks of the slice.</summary>
    private readonly H264IntraSliceDecoder _intra = new();

    /// <summary>The macroblock being decoded.</summary>
    private readonly H264CurrentMacroblock _macroblock;

    /// <summary>The work area that holds the macroblock the intra decoder works on.</summary>
    private readonly H264SliceWork _work;

    /// <summary>Predicts motion vectors for the macroblock being decoded.</summary>
    private readonly H264MotionPrediction _motion = new();

    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The frames the slice predicts from, by reference index.</summary>
    private H264ReferencePicture[]? _references;

    /// <summary>Whether the pictures may use the 8x8 transform.</summary>
    private bool _transform8x8Allowed;

    /// <summary>The number of the slice being decoded.</summary>
    private int _slice;

    /// <summary>The luma quantiser of the macroblock before.</summary>
    private int _quantizer;

    /// <summary>Whether every partition of the macroblock being decoded is at least 8x8, so it may use the 8x8 transform.</summary>
    private bool _allow8x8;

    /// <summary>Initializes a new instance of the <see cref="H264PSliceDecoder"/> class.</summary>
    /// <param name="work">The decoder's working memory.</param>
    internal H264PSliceDecoder(H264SliceWork work)
    {
        _macroblock = work.Macroblock;
        _work = work;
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
    /// <param name="header">The slice header, which gives the starting quantiser and the weights.</param>
    /// <param name="references">Reference list 0.</param>
    internal void Bind(H264Picture picture, H264PictureParameterSet pictureParameterSet, H264LevelScale scale, int slice, H264SliceHeader header, H264ReferencePicture[] references)
    {
        var startingQuantizer = pictureParameterSet.PictureInitialisationQuantiser + header.Tail.QuantiserDelta;
        _picture = picture;
        _references = references;
        _predictor.Bind(picture, pictureParameterSet.WeightedPrediction ? H264InterPredictor.Explicit : H264InterPredictor.Unweighted, header.References.Weights);
        _transform8x8Allowed = pictureParameterSet.Transform8x8;
        _reconstructor.Bind(picture, pictureParameterSet, scale);
        _intra.Bind(picture, pictureParameterSet, scale, slice, startingQuantizer, _work.IntraMacroblock);
        _slice = slice;
        _quantizer = startingQuantizer;
        _motion.Bind(picture, _macroblock, slice, picture.Field0);
    }

    /// <summary>Decodes the macroblocks of a slice.</summary>
    /// <param name="rawByteSequencePayload">The payload of the slice's NAL unit.</param>
    /// <param name="dataBit">The bit index where the slice data starts.</param>
    /// <param name="firstMacroblock">The address of the slice's first macroblock.</param>
    /// <exception cref="InvalidDataException">The slice data is damaged.</exception>
    /// <exception cref="NotSupportedException">The slice uses a feature this decoder does not read.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Decode(ReadOnlySpan<byte> rawByteSequencePayload, long dataBit, int firstMacroblock) => H264ContextAdaptiveVariableLengthCodingSliceLoop.Run(
        this,
        Picture,
        rawByteSequencePayload,
        dataBit,
        firstMacroblock);

    /// <summary>Sets up the macroblock being decoded as an inter macroblock with no motion yet.</summary>
    /// <param name="address">The macroblock's address.</param>
    private void BeginInter(int address)
    {
        H264InterMacroblock.Begin(_macroblock, Picture, _slice, address);
        _allow8x8 = true;
        _motion.Begin();
    }

    /// <summary>Reconstructs a P_Skip macroblock: the prediction from the first reference with the predicted vector.</summary>
    /// <param name="address">The macroblock's address.</param>
    void IH264ContextAdaptiveVariableLengthCodingMacroblocks.SkipMacroblock(int address)
    {
        BeginInter(address);
        var whole = H264PartitionGeometry.Macroblock(H264BTypes.Shape16x16, 0);
        var vector = _motion.Skip();
        SetMotion(whole, 0, vector);
        Compensate(whole, 0, vector);
        Picture.Quantiser[address] = (sbyte)_quantizer;
    }

    /// <summary>Reads and reconstructs one macroblock.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="address">The macroblock's address.</param>
    /// <exception cref="InvalidDataException">The macroblock is damaged.</exception>
    void IH264ContextAdaptiveVariableLengthCodingMacroblocks.DecodeMacroblock(ref MostSignificantBitReader reader, int address)
    {
        var type = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (type >= IntraOffset)
        {
            _intra.Quantiser = _quantizer;
            _intra.DecodeMacroblock(ref reader, address, type - IntraOffset);
            _quantizer = _intra.Quantiser;
            return;
        }

        BeginInter(address);
        if (type >= Partitions8x8)
        {
            ReadSubMacroblocks(ref reader, type == Partitions8x8FirstReference);
        }
        else
        {
            ReadPartitions(ref reader, type);
        }

        ReadResidual(ref reader);
        Picture.Quantiser[address] = (sbyte)_quantizer;
    }

    /// <summary>Reads the coded block pattern, the quantiser change and the residual of an inter macroblock, and adds the residual to the prediction.</summary>
    /// <param name="reader">The bits.</param>
    /// <exception cref="InvalidDataException">The coded block pattern is not valid.</exception>
    private void ReadResidual(ref MostSignificantBitReader reader)
    {
        var code = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (code > H264CodedBlockPattern.MaxCodeNumber)
        {
            throw new InvalidDataException("An H.264 coded block pattern is not valid.");
        }

        var pattern = H264CodedBlockPattern.Lookup(code, false);
        _macroblock.CodedBlockPatternLuma = pattern & H264CodedBlockPattern.LumaMask;
        _macroblock.CodedBlockPatternChroma = pattern >> H264CodedBlockPattern.ChromaShift;
        if (pattern == 0)
        {
            return;
        }

        if (_transform8x8Allowed && _allow8x8 && _macroblock.CodedBlockPatternLuma != 0)
        {
            _macroblock.Transform8x8 = reader.ReadBit();
            Picture.Transform8x8[_macroblock.Address] = _macroblock.Transform8x8;
        }

        _quantizer = H264Layout.NextQuantizer(_quantizer, ExponentialGolomb.ReadSigned(ref reader));
        H264ContextAdaptiveVariableLengthCodingResidual.Read(ref reader, Picture, _macroblock, _slice);
        _reconstructor.AddInterResidual(_macroblock, _quantizer);
    }

    /// <summary>Reads the reference indices and motion vectors of a 16x16, 16x8 or 8x16 macroblock.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="type">The mb_type, 0 to 2.</param>
    private void ReadPartitions(ref MostSignificantBitReader reader, int type)
    {
        var count = type == 0 ? 1 : TwoPartitions;
        Span<int> referenceIndex = stackalloc int[TwoPartitions];
        for (var index = 0; index < count; index++)
        {
            referenceIndex[index] = ReadReferenceIndex(ref reader);
        }

        for (var index = 0; index < count; index++)
        {
            ReadVector(ref reader, H264PartitionGeometry.Macroblock(type, index), referenceIndex[index]);
        }
    }

    /// <summary>Reads the reference indices and motion vectors of a macroblock of four 8x8 partitions.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="firstReferenceOnly">Whether every partition uses the first reference, so no indices are sent.</param>
    /// <exception cref="InvalidDataException">A sub_mb_type is not valid.</exception>
    private void ReadSubMacroblocks(ref MostSignificantBitReader reader, bool firstReferenceOnly)
    {
        Span<int> subTypes = stackalloc int[Groups];
        Span<int> referenceIndex = stackalloc int[Groups];
        for (var group = 0; group < Groups; group++)
        {
            subTypes[group] = (int)ExponentialGolomb.ReadUnsigned(ref reader);
            if (subTypes[group] > MaxSubType)
            {
                throw new InvalidDataException("An H.264 sub-macroblock type is not valid.");
            }

            _allow8x8 &= subTypes[group] == 0;
        }

        for (var group = 0; group < Groups; group++)
        {
            referenceIndex[group] = firstReferenceOnly ? 0 : ReadReferenceIndex(ref reader);
        }

        for (var group = 0; group < Groups; group++)
        {
            for (var part = 0; part < H264PartitionGeometry.SubPartitionCount(subTypes[group]); part++)
            {
                ReadVector(ref reader, H264PartitionGeometry.InGroup(group, subTypes[group], part), referenceIndex[group]);
            }
        }
    }

    /// <summary>Reads ref_idx_l0.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The reference index.</returns>
    /// <exception cref="InvalidDataException">The index names a frame that is not in the list.</exception>
    private int ReadReferenceIndex(ref MostSignificantBitReader reader)
    {
        if (References.Length == 1)
        {
            return 0;
        }

        var index = ExponentialGolomb.ReadTruncated(ref reader, References.Length - 1);
        return index < References.Length ? index : throw new InvalidDataException("An H.264 reference index is not valid.");
    }

    /// <summary>Reads a motion vector difference, adds it to the prediction, and predicts the samples.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The partition's reference index.</param>
    private void ReadVector(ref MostSignificantBitReader reader, H264Partition partition, int referenceIndex)
    {
        var predicted = _motion.Predict(partition, referenceIndex);
        var vector = new MotionVector(predicted.X + ExponentialGolomb.ReadSigned(ref reader), predicted.Y + ExponentialGolomb.ReadSigned(ref reader));
        SetMotion(partition, referenceIndex, vector);
        Compensate(partition, referenceIndex, vector);
    }

    /// <summary>Records the motion of a partition so the partitions and macroblocks that follow can predict from it.</summary>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The reference index.</param>
    /// <param name="vector">The motion vector.</param>
    private void SetMotion(H264Partition partition, int referenceIndex, MotionVector vector)
    {
        H264PMotionStore.Store(Picture, _macroblock.Address, partition, referenceIndex, References[referenceIndex].Picture.UniqueIdentifier, vector);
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
