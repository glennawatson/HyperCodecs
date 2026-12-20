// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;
using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks the fields of the H.265 buffers of VA-API that come from the parameter sets and the slice headers.</summary>
public sealed class VaH265WriterTests
{
    /// <summary>The chroma format of 4:2:2 video.</summary>
    private const int Chroma422 = 2;

    /// <summary>A bit depth the hardware path does not read.</summary>
    private const int TenBits = 10;

    /// <summary>The smallest PCM coding block of the test sequence, as a base 2 logarithm.</summary>
    private const int PcmMinimumLog2 = 3;

    /// <summary>The largest PCM coding block of the test sequence, as a base 2 logarithm.</summary>
    private const int PcmMaximumLog2 = 5;

    /// <summary>The PCM bit depth of the test sequence.</summary>
    private const int PcmBitDepth = 7;

    /// <summary>The number of long-term pictures the test sequence names.</summary>
    private const int LongTermCount = 2;

    /// <summary>The offset to start the tile sizes at in the test block.</summary>
    private const int SizesOffset = 4;

    /// <summary>The size of the test block.</summary>
    private const int BlockSize = 32;

    /// <summary>The first tile boundary of the test sizes.</summary>
    private const int BoundaryFirst = 2;

    /// <summary>The second tile boundary of the test sizes.</summary>
    private const int BoundarySecond = 5;

    /// <summary>The third tile boundary of the test sizes.</summary>
    private const int BoundaryThird = 9;

    /// <summary>The emulation prevention bytes in the test NAL unit.</summary>
    private const int PreventionBytes = 2;

    /// <summary>The offset of the third size in the test block, which no boundary asks for.</summary>
    private const int ThirdSizeAt = SizesOffset + (PreventionBytes * sizeof(ushort));

    /// <summary>The emulation prevention byte.</summary>
    private const byte Prevention = 3;

    /// <summary>The bytes the slice data starts after in the test NAL unit with one emulation prevention byte.</summary>
    private const int DataStartAfterOnePrevention = 3;

    /// <summary>The bytes the slice data starts after in the test NAL unit with two emulation prevention bytes.</summary>
    private const int DataStartAfterTwoPreventions = 7;

    /// <summary>Checks prediction and filter fields and the co-located index sent for P and I slices.</summary>
    /// <param name="sliceType">The HEVC slice type.</param>
    /// <param name="expectedFlags">The packed VA-API slice flags.</param>
    /// <param name="expectedReference">The expected co-located index or no-reference marker.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(H265SliceType.P, 0x3445U, (byte)1)]
    [Arguments(H265SliceType.I, 0x3449U, VaH265Writer.NoReference)]
    public async Task WriteSliceSettings_SliceType_WritesTemporalAndSignedFields(int sliceType, uint expectedFlags, byte expectedReference)
    {
        const int InitialQuantiser = 27;
        const int ActiveReferences = 2;
        const int MergeCandidates = 4;
        var picture = VaTestStreams.PictureParameters(new(false, 1, 1, true, [], [], false)) with
        {
            Quantization = new(InitialQuantiser, false, 0, 0, 0),
        };
        var header = new H265SliceHeader
        {
            SliceType = sliceType,
            TemporalMotionVectorPredictor = true,
            SampleAdaptiveOffsetLuma = true,
            Quantization = new(InitialQuantiser - 1, -1, 1, false),
            Deblocking = new(false, -1, 1, true),
        };
        header.References.CollocatedReferenceIndex = 1;
        header.References.NumberReferenceIndexL0 = ActiveReferences;
        header.References.MaximumMergeCandidate = MergeCandidates;
        var block = new VaBlock(VaH265Layout.SliceSize);

        VaH265Writer.WriteSliceSettings(block, header, picture);

        await Assert.That(VaH265Writer.SliceFlags(header, last: true)).IsEqualTo(expectedFlags);
        await Assert.That(block.Bytes[VaH265Layout.CollocatedReferenceIndex]).IsEqualTo(expectedReference);
        await Assert.That(block.Bytes[VaH265Layout.NumberReferenceIndexList0ActiveMinus1]).IsEqualTo((byte)1);
        await Assert.That(block.Bytes[VaH265Layout.NumberReferenceIndexList1ActiveMinus1]).IsEqualTo((byte)0);
        await Assert.That(block.Bytes[VaH265Layout.SliceQuantiserDelta]).IsEqualTo(byte.MaxValue);
        await Assert.That(block.Bytes[VaH265Layout.SliceChromaBlueQuantiserOffset]).IsEqualTo(byte.MaxValue);
        await Assert.That(block.Bytes[VaH265Layout.SliceChromaRedQuantiserOffset]).IsEqualTo((byte)1);
        await Assert.That(block.Bytes[VaH265Layout.SliceBetaOffsetDividedBy2]).IsEqualTo(byte.MaxValue);
        await Assert.That(block.Bytes[VaH265Layout.SliceClipThresholdOffsetDividedBy2]).IsEqualTo((byte)1);
        await Assert.That(block.Bytes[VaH265Layout.FiveMinusMaximumNumberMergeCandidate]).IsEqualTo((byte)1);
    }

    /// <summary>Checks independent flags for a random-access picture and a picture made entirely of intra slices.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task ParsingFields_IdrNalAndSliceType_AreReportedIndependently()
    {
        const uint RandomAccess = 0x0800;
        const uint Refresh = 0x1000;
        const uint Intra = 0x2000;
        var sequence = Sequence();
        var picture = VaTestStreams.PictureParameters(new(false, 1, 1, true, [], [], false));
        var slice = new H265HardwareSlice();
        slice.Header.SliceType = H265SliceType.I;
        byte[] idr = [0x26, 1];
        var current = new H265HardwarePicture(new(sequence), sequence, picture, new(), [], [slice], idr);
        const uint Mask = RandomAccess | Refresh | Intra;
        var intra = VaH265Writer.ParsingFields(current) & Mask;
        slice.Header.SliceType = H265SliceType.P;
        var inter = VaH265Writer.ParsingFields(current) & Mask;
        await Assert.That(intra).IsEqualTo(Mask);
        await Assert.That(inter).IsEqualTo(RandomAccess | Refresh);
    }

    /// <summary>Checks signed differences and offsets in the VA-API prediction weights without opening a video device.</summary>
    /// <param name="bidirectional">Whether the slice has weights for the second list.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriteWeights_LumaAndChroma_WritesDeltasAndSignedOffsets(bool bidirectional)
    {
        const int LumaDenominator = 2;
        const int ChromaDenominator = 1;
        const int LumaWeight = (1 << LumaDenominator) - 1;
        const int ChromaWeight = (1 << ChromaDenominator) + 1;
        var weights = new H265PredictionWeights { LumaLog2Denominator = LumaDenominator, ChromaLog2Denominator = ChromaDenominator, HasList1 = bidirectional };
        var block = new VaBlock(VaH265Layout.SliceSize);
        weights.List0.Begin(1);
        weights.List0.LumaWeight[0] = LumaWeight;
        weights.List0.LumaOffset[0] = -1;
        weights.List0.ChromaWeight[0] = ChromaWeight;
        weights.List0.ChromaWeight[1] = 1 << ChromaDenominator;
        weights.List0.ChromaOffset[0] = -1;
        weights.List1Storage.CopyFrom(weights.List0);

        VaH265Writer.WriteWeights(block, weights);

        await Assert.That(block.Bytes[VaH265Layout.LumaLogarithm2WeightDenominator]).IsEqualTo((byte)LumaDenominator);
        await Assert.That(block.Bytes[VaH265Layout.DeltaChromaLogarithm2WeightDenominator]).IsEqualTo(byte.MaxValue);
        await Assert.That(block.Bytes[VaH265Layout.DeltaLumaWeightList0]).IsEqualTo(byte.MaxValue);
        await Assert.That(block.Bytes[VaH265Layout.LumaOffsetList0]).IsEqualTo(byte.MaxValue);
        await Assert.That(block.Bytes[VaH265Layout.DeltaChromaWeightList0]).IsEqualTo((byte)1);
        await Assert.That(block.Bytes[VaH265Layout.DeltaChromaWeightList0 + 1]).IsEqualTo((byte)0);
        await Assert.That(block.Bytes[VaH265Layout.ChromaOffsetList0]).IsEqualTo(byte.MaxValue);
        await Assert.That(block.Bytes[VaH265Layout.LumaOffsetList1]).IsEqualTo(bidirectional ? byte.MaxValue : (byte)0);
        await Assert.That(block.Bytes[VaH265Layout.DeltaChromaWeightList1]).IsEqualTo(bidirectional ? (byte)1 : (byte)0);
    }

    /// <summary>A plain 8 bit 4:2:0 stream is supported, and each unsupported feature on its own makes a stream unsupported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task IsSupported_EachUnsupportedFeature_RefusesTheStream()
    {
        var sps = Sequence();
        var range = sps.Range;

        await Assert.That(VaH265Writer.IsSupported(sps)).IsTrue();
        await Assert.That(VaH265Writer.IsSupported(sps with { ChromaFormat = Chroma422 })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { BitDepthLuma = TenBits })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { BitDepthChroma = TenBits })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { Scaling = H265ScalingLists.Default })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { Range = range with { TransformSkipRotation = true } })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { Range = range with { TransformSkipContext = true } })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { Range = range with { ImplicitResidualDifferentialPulseCodeModulation = true } })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { Range = range with { ExplicitResidualDifferentialPulseCodeModulation = true } })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { Range = range with { PersistentRice = true } })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { Range = range with { ExtendedPrecision = true } })).IsFalse();
        await Assert.That(VaH265Writer.IsSupported(sps with { Range = range with { CabacBypassAlignment = true } })).IsFalse();
    }

    /// <summary>Emulation prevention bytes are counted up to the byte where the slice data starts, and no further.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CountPreventionBytes_ByteAfterTwoZeros_CountsUpToTheDataStart()
    {
        byte[] none = [1, 2, Prevention, Prevention, Prevention];
        byte[] zerosThenOther = [0, 0, 1, 0, 0, 2];
        byte[] one = [0, 0, Prevention, 1, 2, 0, 0, Prevention, 1];

        await Assert.That(VaH265Writer.CountPreventionBytes(none, none.Length)).IsEqualTo(0);
        await Assert.That(VaH265Writer.CountPreventionBytes(zerosThenOther, zerosThenOther.Length)).IsEqualTo(0);
        await Assert.That(VaH265Writer.CountPreventionBytes(one, DataStartAfterOnePrevention)).IsEqualTo(1);
        await Assert.That(VaH265Writer.CountPreventionBytes(one, DataStartAfterTwoPreventions)).IsEqualTo(PreventionBytes);
        await Assert.That(VaH265Writer.CountPreventionBytes(one, 0)).IsEqualTo(0);
    }

    /// <summary>Tile sizes are written minus 1 from the boundaries, without the last tile, and never past the room in the buffer.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WriteSizes_Boundaries_WritesAllButTheLastTileWithinTheCapacity()
    {
        int[] boundaries = [0, BoundaryFirst, BoundarySecond, BoundaryThird];
        VaBlock full = new(BlockSize);
        VaBlock limited = new(BlockSize);

        VaH265Writer.WriteSizes(full, SizesOffset, BlockSize, boundaries);
        VaH265Writer.WriteSizes(limited, SizesOffset, 1, boundaries);

        await Assert.That(BitConverter.ToUInt16(full.Bytes, SizesOffset)).IsEqualTo((ushort)(BoundaryFirst - 1));
        await Assert.That(BitConverter.ToUInt16(full.Bytes, SizesOffset + sizeof(ushort))).IsEqualTo((ushort)(BoundarySecond - BoundaryFirst - 1));
        await Assert.That(BitConverter.ToUInt16(full.Bytes, ThirdSizeAt)).IsEqualTo((ushort)0);
        await Assert.That(BitConverter.ToUInt16(limited.Bytes, SizesOffset)).IsEqualTo((ushort)(BoundaryFirst - 1));
        await Assert.That(BitConverter.ToUInt16(limited.Bytes, SizesOffset + sizeof(ushort))).IsEqualTo((ushort)0);
    }

    /// <summary>A reference picture is flagged by how it is held and by which part of the reference picture set holds it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReferenceFlags_EachKindOfReference_SetsItsFlags()
    {
        var sps = Sequence();
        H265Picture before = new(sps);
        H265Picture after = new(sps);
        H265Picture longTerm = new(sps) { ReferenceState = H265Picture.LongTerm };
        H265Picture unlisted = new(sps);
        H265ReferencePictureSet set = new();
        set.ShortTermCurrentBefore.Add(before);
        set.ShortTermCurrentAfter.Add(after);
        set.LongTermCurrent.Add(longTerm);

        await Assert.That(VaH265Writer.ReferenceFlags(before, set)).IsEqualTo(VaH265Writer.ShortTermCurrentBeforeFlag);
        await Assert.That(VaH265Writer.ReferenceFlags(after, set)).IsEqualTo(VaH265Writer.ShortTermCurrentAfterFlag);
        await Assert.That(VaH265Writer.ReferenceFlags(longTerm, set)).IsEqualTo(VaH265Writer.LongTermFlag | VaH265Writer.LongTermCurrentFlag);
        await Assert.That(VaH265Writer.ReferenceFlags(unlisted, set)).IsEqualTo(0U);
    }

    /// <summary>The PCM and long-term fields are written when the sequence uses them, and are zero when it does not.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WriteSequenceParameters_PcmAndLongTermPictures_WritesTheirFields()
    {
        var sps = Sequence();
        var pcm = sps with
        {
            Pcm = new(true, PcmBitDepth, PcmBitDepth, PcmMinimumLog2, PcmMaximumLog2, false),
            LongTerm = new(true, [1, LongTermCount], [true, false]),
        };
        VaBlock plain = new(VaH265Layout.PictureSize);
        VaBlock used = new(VaH265Layout.PictureSize);

        VaH265Writer.WriteSequenceParameters(plain, sps with { Pcm = sps.Pcm with { Enabled = false }, LongTerm = sps.LongTerm with { Present = false } });
        VaH265Writer.WriteSequenceParameters(used, pcm);

        await Assert.That(plain.Bytes[VaH265Layout.Logarithm2MinimumPcmCodingBlockMinus3]).IsEqualTo((byte)0);
        await Assert.That(plain.Bytes[VaH265Layout.Logarithm2DifferenceMaximumMinimumPcmCodingBlock]).IsEqualTo((byte)0);
        await Assert.That(plain.Bytes[VaH265Layout.NumberLongTermReferencePictureSequenceParameterSet]).IsEqualTo((byte)0);
        await Assert.That(used.Bytes[VaH265Layout.Logarithm2MinimumPcmCodingBlockMinus3]).IsEqualTo((byte)0);
        await Assert.That(used.Bytes[VaH265Layout.Logarithm2DifferenceMaximumMinimumPcmCodingBlock]).IsEqualTo((byte)(PcmMaximumLog2 - PcmMinimumLog2));
        await Assert.That(used.Bytes[VaH265Layout.PcmBitDepthLumaMinus1]).IsEqualTo((byte)(PcmBitDepth - 1));
        await Assert.That(used.Bytes[VaH265Layout.NumberLongTermReferencePictureSequenceParameterSet]).IsEqualTo((byte)LongTermCount);
    }

    /// <summary>Reads the sequence parameter set of an H.265 fixture.</summary>
    /// <returns>The set.</returns>
    private static H265SequenceParameterSet Sequence() => Required.Value(H265Decoder.ReadFirstSequenceParameterSet(VaTestStreams.VideoTrack(VaTestStreams.H265File)));
}
