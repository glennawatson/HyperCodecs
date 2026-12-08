// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H265;

/// <summary>Reads sequence parameter sets (7.3.2.2).</summary>
internal static class H265SequenceParameterSetReader
{
    /// <summary>The largest sequence parameter set number.</summary>
    private const int MaximumIdentifier = 15;

    /// <summary>The bits of the video parameter set number.</summary>
    private const int VideoParameterSetIdentifierBits = 4;

    /// <summary>The bits of the number of sub-layers.</summary>
    private const int SubLayerBits = 3;

    /// <summary>The chroma format whose planes may be coded separately.</summary>
    private const int ChromaFormat444 = 3;

    /// <summary>The offset added to the coded bit depths.</summary>
    private const int BitDepthBase = 8;

    /// <summary>The offset added to the coded size of the picture order count field.</summary>
    private const int PictureOrderCountBitsBase = 4;

    /// <summary>The offset added to the coded smallest coding block size.</summary>
    private const int MinimumCodingBlockBase = 3;

    /// <summary>The offset added to the coded smallest transform block size.</summary>
    private const int MinimumTransformBlockBase = 2;

    /// <summary>The most bits a picture order count field may have.</summary>
    private const int MaximumPictureOrderCountBits = 16;

    /// <summary>The most sizes along one side that this reader accepts.</summary>
    private const int MaximumPictureSide = 16_384;

    /// <summary>The most short-term reference picture sets a sequence parameter set may list.</summary>
    private const int MaximumShortTermSets = 64;

    /// <summary>The most long-term reference pictures a sequence parameter set may list.</summary>
    private const int MaximumLongTerm = 32;

    /// <summary>The bits of the sizes in the pulse code modulation settings.</summary>
    private const int PcmDepthBits = 4;

    /// <summary>The bits of the extension flags that follow the first four.</summary>
    private const int ExtensionBits = 4;

    /// <summary>The largest bit depth this decoder reads.</summary>
    private const int MaximumBitDepth = 16;

    /// <summary>Reads a sequence parameter set.</summary>
    /// <param name="rawByteSequencePayload">The payload of the NAL unit, without its header and emulation prevention bytes.</param>
    /// <returns>The set.</returns>
    /// <exception cref="InvalidDataException">The set is damaged.</exception>
    /// <exception cref="NotSupportedException">The set uses a feature this decoder does not read.</exception>
    internal static H265SequenceParameterSet Read(ReadOnlySpan<byte> rawByteSequencePayload)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        reader.Skip(VideoParameterSetIdentifierBits);
        var maximumSubLayersMinus1 = (int)reader.Read(SubLayerBits);
        reader.Skip(1);
        var profile = H265ProfileTier.Read(ref reader, maximumSubLayersMinus1);
        var identifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var chromaFormat = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var separate = chromaFormat == ChromaFormat444 && reader.ReadBit();
        var width = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var height = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var crop = ReadCrop(ref reader, chromaFormat);
        var depthLuma = BitDepthBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var depthChroma = BitDepthBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var log2MaximumPictureOrderCountLeastSignificantBits = PictureOrderCountBitsBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var ordering = ReadOrdering(ref reader, maximumSubLayersMinus1);
        var blocks = ReadBlocks(ref reader);
        var scaling = ReadScaling(ref reader);
        var asymmetricMotionPartition = reader.ReadBit();
        var usesSampleAdaptiveOffset = reader.ReadBit();
        var pcm = ReadPcm(ref reader);
        var sets = ReadShortTermSets(ref reader);
        var longTerm = ReadLongTerm(ref reader, log2MaximumPictureOrderCountLeastSignificantBits);
        var temporalMotionVectorPredictor = reader.ReadBit();
        var strong = reader.ReadBit();
        if (reader.ReadBit())
        {
            H265VideoUsabilityInformationReader.Skip(ref reader, maximumSubLayersMinus1);
        }

        var range = ReadExtensions(ref reader);
        var sequenceParameterSet = new H265SequenceParameterSet(
            identifier,
            profile,
            chromaFormat,
            separate,
            width,
            height,
            crop,
            depthLuma,
            depthChroma,
            log2MaximumPictureOrderCountLeastSignificantBits,
            ordering,
            blocks,
            new(asymmetricMotionPartition, usesSampleAdaptiveOffset, strong, temporalMotionVectorPredictor),
            pcm,
            scaling,
            sets,
            longTerm,
            range);
        Validate(sequenceParameterSet, reader.IsOverrun);
        return sequenceParameterSet;
    }

    /// <summary>Reads the scaling list flags and the lists.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The lists, or <see langword="null"/> when scaling lists are off.</returns>
    private static H265ScalingLists? ReadScaling(ref MostSignificantBitReader reader)
    {
        if (!reader.ReadBit())
        {
            return null;
        }

        return reader.ReadBit() ? H265ScalingLists.Read(ref reader) : H265ScalingLists.Default;
    }

    /// <summary>Reads the conformance window and turns its offsets into luma samples.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="chromaFormat">The chroma format.</param>
    /// <returns>The crop.</returns>
    private static VideoCrop ReadCrop(ref MostSignificantBitReader reader, int chromaFormat)
    {
        if (!reader.ReadBit())
        {
            return default;
        }

        var unitX = ChromaSampling.SubWidth(chromaFormat);
        var unitY = ChromaSampling.SubHeight(chromaFormat);
        var left = (int)ExponentialGolomb.ReadUnsigned(ref reader) * unitX;
        var right = (int)ExponentialGolomb.ReadUnsigned(ref reader) * unitX;
        var top = (int)ExponentialGolomb.ReadUnsigned(ref reader) * unitY;
        var bottom = (int)ExponentialGolomb.ReadUnsigned(ref reader) * unitY;
        return new(left, right, top, bottom);
    }

    /// <summary>Reads the decoded picture buffer limits, keeping those of the highest sub-layer.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="maximumSubLayersMinus1">The number of temporal sub-layers less one.</param>
    /// <returns>The limits.</returns>
    private static H265SubLayerOrdering ReadOrdering(ref MostSignificantBitReader reader, int maximumSubLayersMinus1)
    {
        var allLayers = reader.ReadBit();
        var ordering = default(H265SubLayerOrdering);
        for (var index = allLayers ? 0 : maximumSubLayersMinus1; index <= maximumSubLayersMinus1; index++)
        {
            var buffering = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
            var reorder = (int)ExponentialGolomb.ReadUnsigned(ref reader);
            var latency = (int)ExponentialGolomb.ReadUnsigned(ref reader);
            ordering = new(buffering, reorder, latency);
        }

        return ordering;
    }

    /// <summary>Reads the block sizes.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The sizes.</returns>
    private static H265BlockSizes ReadBlocks(ref MostSignificantBitReader reader)
    {
        var minimumCodingBlock = MinimumCodingBlockBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var codingTreeBlock = minimumCodingBlock + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var minimumTransformBlock = MinimumTransformBlockBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var maximumTransformBlock = minimumTransformBlock + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var depthInter = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var depthIntra = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        return new(minimumCodingBlock, codingTreeBlock, minimumTransformBlock, maximumTransformBlock, depthInter, depthIntra);
    }

    /// <summary>Reads the pulse code modulation settings.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The settings.</returns>
    private static H265Pcm ReadPcm(ref MostSignificantBitReader reader)
    {
        if (!reader.ReadBit())
        {
            return default;
        }

        var depthLuma = 1 + (int)reader.Read(PcmDepthBits);
        var depthChroma = 1 + (int)reader.Read(PcmDepthBits);
        var minimumCodingBlock = MinimumCodingBlockBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var maximumCodingBlock = minimumCodingBlock + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        return new(true, depthLuma, depthChroma, minimumCodingBlock, maximumCodingBlock, reader.ReadBit());
    }

    /// <summary>Reads the short-term reference picture sets.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The sets.</returns>
    /// <exception cref="InvalidDataException">The set lists too many sets.</exception>
    private static List<H265ShortTermReferencePictureSet> ReadShortTermSets(ref MostSignificantBitReader reader)
    {
        var count = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (count > MaximumShortTermSets)
        {
            throw new InvalidDataException("A sequence parameter set lists too many short-term reference picture sets.");
        }

        var sets = new List<H265ShortTermReferencePictureSet>(count);
        for (var index = 0; index < count; index++)
        {
            var set = new H265ShortTermReferencePictureSet();
            H265ShortTermReferencePictureSetReader.Read(ref reader, index, count, sets, set);
            sets.Add(set);
        }

        return sets;
    }

    /// <summary>Reads the long-term reference pictures.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="pictureOrderCountBits">The bits of the low picture order count.</param>
    /// <returns>The candidates.</returns>
    /// <exception cref="InvalidDataException">The set lists too many candidates.</exception>
    private static H265LongTermSequenceParameterSet ReadLongTerm(ref MostSignificantBitReader reader, int pictureOrderCountBits)
    {
        if (!reader.ReadBit())
        {
            return new(false, [], []);
        }

        var count = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (count > MaximumLongTerm)
        {
            throw new InvalidDataException("A sequence parameter set lists too many long-term reference pictures.");
        }

        var leastSignificantBits = new int[count];
        var used = new bool[count];
        for (var index = 0; index < count; index++)
        {
            leastSignificantBits[index] = (int)reader.Read(pictureOrderCountBits);
            used[index] = reader.ReadBit();
        }

        return new(true, leastSignificantBits, used);
    }

    /// <summary>Reads the extension flags and the range extension.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The range tools.</returns>
    /// <exception cref="NotSupportedException">The set uses an extension this decoder does not read.</exception>
    private static H265RangeTools ReadExtensions(ref MostSignificantBitReader reader)
    {
        if (!reader.ReadBit())
        {
            return default;
        }

        var range = reader.ReadBit();
        var multilayer = reader.ReadBit();
        var extension3d = reader.ReadBit();
        var screenContent = reader.ReadBit();
        reader.Skip(ExtensionBits);
        if (extension3d || screenContent)
        {
            throw new NotSupportedException("3D and screen content extensions of H.265 are not supported.");
        }

        var tools = range ? ReadRangeExtension(ref reader) : default;
        if (multilayer)
        {
            reader.Skip(1);
        }

        return tools;
    }

    /// <summary>Reads the range extension flags.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The flags.</returns>
    private static H265RangeTools ReadRangeExtension(ref MostSignificantBitReader reader) =>
        new(
            reader.ReadBit(),
            reader.ReadBit(),
            reader.ReadBit(),
            reader.ReadBit(),
            reader.ReadBit(),
            reader.ReadBit(),
            reader.ReadBit(),
            reader.ReadBit(),
            reader.ReadBit());

    /// <summary>Checks the values of a set.</summary>
    /// <param name="sequenceParameterSet">The set.</param>
    /// <param name="overrun">Whether the bits ran out.</param>
    /// <exception cref="InvalidDataException">A value is out of range.</exception>
    private static void Validate(H265SequenceParameterSet sequenceParameterSet, bool overrun)
    {
        if (overrun || !SizeInRange(sequenceParameterSet) || !BlocksInRange(sequenceParameterSet.Blocks))
        {
            throw new InvalidDataException("The H.265 sequence parameter set is damaged or out of range.");
        }
    }

    /// <summary>Checks the ids, picture size and bit depths.</summary>
    /// <param name="sequenceParameterSet">The set.</param>
    /// <returns><see langword="true"/> when they are in range.</returns>
    private static bool SizeInRange(H265SequenceParameterSet sequenceParameterSet) =>
        sequenceParameterSet.Identifier <= MaximumIdentifier
        && sequenceParameterSet.ChromaFormat <= ChromaFormat444
        && sequenceParameterSet.Width is > 0 and <= MaximumPictureSide
        && sequenceParameterSet.Height is > 0 and <= MaximumPictureSide
        && sequenceParameterSet.BitDepthLuma <= MaximumBitDepth
        && sequenceParameterSet.BitDepthChroma <= MaximumBitDepth
        && sequenceParameterSet.Log2MaximumPictureOrderCountLeastSignificantBits <= MaximumPictureOrderCountBits;

    /// <summary>Checks the block sizes.</summary>
    /// <param name="blocks">The sizes.</param>
    /// <returns><see langword="true"/> when they are in range.</returns>
    private static bool BlocksInRange(H265BlockSizes blocks) =>
        blocks.CodingTreeBlockLog2 <= H265CodingLimits.MaximumCodingTreeBlockLog2
        && blocks.MaximumTransformBlockLog2 <= Math.Min(blocks.CodingTreeBlockLog2, H265CodingLimits.MaximumTransformBlockLog2)
        && blocks.MinimumTransformBlockLog2 < blocks.MinimumCodingBlockLog2;
}
