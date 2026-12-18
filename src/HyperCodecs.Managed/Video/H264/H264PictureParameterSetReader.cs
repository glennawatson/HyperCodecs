// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads picture parameter sets.</summary>
internal static class H264PictureParameterSetReader
{
    /// <summary>The largest picture parameter set number.</summary>
    private const int MaxIdentifier = 255;

    /// <summary>The largest sequence parameter set number.</summary>
    private const int MaxSequenceParameterSetIdentifier = 31;

    /// <summary>The most reference pictures in a list.</summary>
    private const int MaxReferenceIndex = 32;

    /// <summary>The 8x8 lists that follow the six 4x4 lists in the syntax when the transform is on and the colour planes are not all full size.</summary>
    private const int Lists8x8Narrow = 2;

    /// <summary>The 8x8 lists for 4:4:4 video.</summary>
    private const int Lists8x8Wide = 6;

    /// <summary>The chroma format of 4:4:4 video.</summary>
    private const int ChromaFormat444 = 3;

    /// <summary>The offset of the quantiser the picture starts from.</summary>
    private const int QuantiserBase = 26;

    /// <summary>The bits of the weighted bi-prediction mode.</summary>
    private const int WeightedBits = 2;

    /// <summary>Reads a picture parameter set.</summary>
    /// <param name="rawByteSequencePayload">The payload of the NAL unit, without its header and emulation prevention bytes.</param>
    /// <param name="sequence">The sequence parameter set the picture parameter set names.</param>
    /// <returns>The set.</returns>
    /// <exception cref="InvalidDataException">The set is damaged.</exception>
    /// <exception cref="NotSupportedException">The set uses a feature this decoder does not read.</exception>
    internal static H264PictureParameterSet Read(ReadOnlySpan<byte> rawByteSequencePayload, H264SequenceParameterSet sequence)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        var identifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var sequenceParameterSetIdentifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var contextAdaptiveBinaryArithmeticCoding = reader.ReadBit();
        var bottomPictureOrderCount = reader.ReadBit();
        var sliceGroupCountMinusOne = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var sliceGroups = sliceGroupCountMinusOne > 0 ? H264SliceGroupReader.Read(ref reader, sliceGroupCountMinusOne) : null;
        var list0 = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var list1 = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var weighted = reader.ReadBit();
        var bidirectionalPrediction = (int)reader.Read(WeightedBits);
        var initialQuantizer = QuantiserBase + ExponentialGolomb.ReadSigned(ref reader);
        var switchingQuantiser = QuantiserBase + ExponentialGolomb.ReadSigned(ref reader);
        var chromaOffset = ExponentialGolomb.ReadSigned(ref reader);
        var deblocking = reader.ReadBit();
        var constrained = reader.ReadBit();
        var redundant = reader.ReadBit();
        var extension = ExponentialGolomb.MoreData(reader.BitPosition, ExponentialGolomb.StopBit(rawByteSequencePayload)) ? ReadExtension(ref reader, sequence) : new H264PictureParameterSetExtension(
            false,
            sequence.Scaling,
            chromaOffset);
        if (reader.IsOverrun || identifier > MaxIdentifier || sequenceParameterSetIdentifier > MaxSequenceParameterSetIdentifier || list0 > MaxReferenceIndex || list1 > MaxReferenceIndex)
        {
            throw new InvalidDataException("An H.264 picture parameter set is damaged.");
        }

        return new(
            identifier,
            sequenceParameterSetIdentifier,
            contextAdaptiveBinaryArithmeticCoding,
            bottomPictureOrderCount,
            list0,
            list1,
            weighted,
            bidirectionalPrediction,
            initialQuantizer,
            chromaOffset,
            extension.SecondChromaOffset,
            deblocking,
            constrained,
            redundant,
            extension.Transform8x8,
            extension.Scaling,
            switchingQuantiser,
            sliceGroups);
    }

    /// <summary>Reads the number of the sequence parameter set that a picture parameter set names, so the right one can be found to read it with.</summary>
    /// <param name="rawByteSequencePayload">The payload of the NAL unit.</param>
    /// <returns>The sequence parameter set number.</returns>
    internal static int ReadSequenceIdentifier(ReadOnlySpan<byte> rawByteSequencePayload)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        _ = ExponentialGolomb.ReadUnsigned(ref reader);
        return (int)ExponentialGolomb.ReadUnsigned(ref reader);
    }

    /// <summary>Reads the part that high profile streams add: the 8x8 transform, scaling lists and the second chroma offset.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <returns>What was read.</returns>
    private static H264PictureParameterSetExtension ReadExtension(ref MostSignificantBitReader reader, H264SequenceParameterSet sequence)
    {
        var transform8x8 = reader.ReadBit();
        var scaling = sequence.Scaling;
        if (reader.ReadBit())
        {
            var wide = sequence.ChromaFormat == ChromaFormat444;
            var lists8x8 = 0;
            if (transform8x8)
            {
                lists8x8 = wide ? Lists8x8Wide : Lists8x8Narrow;
            }

            scaling = H264ScalingLists.Read(ref reader, H264ScalingLists.Count4x4 + lists8x8, sequence.SequenceScaling);
        }

        return new(transform8x8, scaling, ExponentialGolomb.ReadSigned(ref reader));
    }
}
