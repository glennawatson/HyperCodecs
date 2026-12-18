// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H265;

/// <summary>Steps over the video usability information of a sequence parameter set (E.2.1), which does not change the decoded samples.</summary>
internal static class H265VideoUsabilityInformationReader
{
    /// <summary>The aspect ratio indicator that says the ratio follows as two 16 bit numbers.</summary>
    private const int ExtendedSampleAspectRatio = 255;

    /// <summary>The bits of the two parts of an extended aspect ratio.</summary>
    private const int SampleAspectRatioBits = 32;

    /// <summary>The bits of the aspect ratio indicator.</summary>
    private const int AspectBits = 8;

    /// <summary>The bits of the video format and the full range flag.</summary>
    private const int VideoFormatBits = 4;

    /// <summary>The bits of the three colour description numbers.</summary>
    private const int ColourDescriptionBits = 24;

    /// <summary>The bits of the number of units in a tick and the time scale.</summary>
    private const int TimingBits = 64;

    /// <summary>The bits of the flags that follow the chroma location: neutral chroma, field sequence and frame field information.</summary>
    private const int ThreeFlags = 3;

    /// <summary>The unsigned numbers of the default display window.</summary>
    private const int WindowNumbers = 4;

    /// <summary>The unsigned numbers of the bitstream restriction after its three flags.</summary>
    private const int RestrictionNumbers = 5;

    /// <summary>The flags that start the bitstream restriction.</summary>
    private const int RestrictionFlags = 3;

    /// <summary>The bits of the scales of a hypothetical reference decoder.</summary>
    private const int HypotheticalReferenceDecoderScaleBits = 8;

    /// <summary>The bits of the four fields that make up the sub-picture parameters.</summary>
    private const int SubPictureBits = 19;

    /// <summary>The bits of the three delay length fields.</summary>
    private const int DelayLengthBits = 15;

    /// <summary>The unsigned numbers of the chroma sample location.</summary>
    private const int ChromaLocationNumbers = 2;

    /// <summary>The unsigned numbers of a coded picture buffer entry: bit rate and size.</summary>
    private const int CodedPictureBufferNumbers = 2;

    /// <summary>The unsigned numbers of a coded picture buffer entry with sub-picture parameters.</summary>
    private const int SubPictureCodedPictureBufferNumbers = 4;

    /// <summary>The bits of the cpb size scale of sub-pictures.</summary>
    private const int DecodingUnitScaleBits = 4;

    /// <summary>Skips the video usability information.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="maximumSubLayersMinus1">The number of temporal sub-layers less one.</param>
    internal static void Skip(ref MostSignificantBitReader reader, int maximumSubLayersMinus1)
    {
        if (reader.ReadBit() && reader.Read(AspectBits) == ExtendedSampleAspectRatio)
        {
            reader.Skip(SampleAspectRatioBits);
        }

        if (reader.ReadBit())
        {
            reader.Skip(1);
        }

        SkipSignalType(ref reader);
        if (reader.ReadBit())
        {
            SkipNumbers(ref reader, ChromaLocationNumbers);
        }

        BitHelpers.Skip(ref reader, ThreeFlags);
        if (reader.ReadBit())
        {
            SkipNumbers(ref reader, WindowNumbers);
        }

        SkipTiming(ref reader, maximumSubLayersMinus1);
        if (!reader.ReadBit())
        {
            return;
        }

        BitHelpers.Skip(ref reader, RestrictionFlags);
        SkipNumbers(ref reader, RestrictionNumbers);
    }

    /// <summary>Skips the video signal type and colour description.</summary>
    /// <param name="reader">The bits.</param>
    private static void SkipSignalType(ref MostSignificantBitReader reader)
    {
        if (!reader.ReadBit())
        {
            return;
        }

        reader.Skip(VideoFormatBits);
        if (reader.ReadBit())
        {
            reader.Skip(ColourDescriptionBits);
        }
    }

    /// <summary>Skips the timing information and the hypothetical reference decoder parameters.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="maximumSubLayersMinus1">The number of temporal sub-layers less one.</param>
    private static void SkipTiming(ref MostSignificantBitReader reader, int maximumSubLayersMinus1)
    {
        if (!reader.ReadBit())
        {
            return;
        }

        BitHelpers.Skip(ref reader, TimingBits);
        if (reader.ReadBit())
        {
            _ = ExponentialGolomb.ReadUnsigned(ref reader);
        }

        if (reader.ReadBit())
        {
            SkipHypotheticalReferenceDecoder(ref reader, true, maximumSubLayersMinus1);
        }
    }

    /// <summary>Skips unsigned Exp-Golomb numbers.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="count">How many.</param>
    private static void SkipNumbers(ref MostSignificantBitReader reader, int count)
    {
        for (var index = 0; index < count; index++)
        {
            _ = ExponentialGolomb.ReadUnsigned(ref reader);
        }
    }

    /// <summary>Skips the hypothetical reference decoder parameters (E.2.2).</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="commonInformationPresent">Whether the parameters common to all sub-layers are present.</param>
    /// <param name="maximumSubLayersMinus1">The number of temporal sub-layers less one.</param>
    private static void SkipHypotheticalReferenceDecoder(ref MostSignificantBitReader reader, bool commonInformationPresent, int maximumSubLayersMinus1)
    {
        var hasNetworkAbstractionLayerBufferingParameters = false;
        var hasVideoCodingLayerBufferingParameters = false;
        var subPicture = false;
        if (commonInformationPresent)
        {
            hasNetworkAbstractionLayerBufferingParameters = reader.ReadBit();
            hasVideoCodingLayerBufferingParameters = reader.ReadBit();
            if (hasNetworkAbstractionLayerBufferingParameters || hasVideoCodingLayerBufferingParameters)
            {
                subPicture = reader.ReadBit();
                if (subPicture)
                {
                    reader.Skip(SubPictureBits);
                }

                reader.Skip(HypotheticalReferenceDecoderScaleBits);
                if (subPicture)
                {
                    reader.Skip(DecodingUnitScaleBits);
                }

                reader.Skip(DelayLengthBits);
            }
        }

        for (var index = 0; index <= maximumSubLayersMinus1; index++)
        {
            SkipSubLayerHypotheticalReferenceDecoder(ref reader, hasNetworkAbstractionLayerBufferingParameters, hasVideoCodingLayerBufferingParameters, subPicture);
        }
    }

    /// <summary>Skips the parameters of one sub-layer.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="hasNetworkAbstractionLayerBufferingParameters">Whether NAL parameters follow.</param>
    /// <param name="hasVideoCodingLayerBufferingParameters">Whether VCL parameters follow.</param>
    /// <param name="subPicture">Whether the sub-picture parameters are present.</param>
    private static void SkipSubLayerHypotheticalReferenceDecoder(
        ref MostSignificantBitReader reader,
        bool hasNetworkAbstractionLayerBufferingParameters,
        bool hasVideoCodingLayerBufferingParameters,
        bool subPicture)
    {
        var fixedGeneral = reader.ReadBit();
        var fixedWithinCodedVideoSequence = fixedGeneral || reader.ReadBit();
        var lowDelay = false;
        if (fixedWithinCodedVideoSequence)
        {
            _ = ExponentialGolomb.ReadUnsigned(ref reader);
        }
        else
        {
            lowDelay = reader.ReadBit();
        }

        var codedPictureBufferCount = 1;
        if (!lowDelay)
        {
            codedPictureBufferCount += (int)ExponentialGolomb.ReadUnsigned(ref reader);
        }

        for (var pass = 0; pass < (hasNetworkAbstractionLayerBufferingParameters ? 1 : 0) + (hasVideoCodingLayerBufferingParameters ? 1 : 0); pass++)
        {
            for (var index = 0; index < codedPictureBufferCount; index++)
            {
                SkipNumbers(ref reader, subPicture ? SubPictureCodedPictureBufferNumbers : CodedPictureBufferNumbers);
                reader.Skip(1);
            }
        }
    }
}
