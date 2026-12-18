// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads sequence parameter sets.</summary>
internal static class H264SequenceParameterSetReader
{
    /// <summary>The largest sequence parameter set number.</summary>
    private const int MaxIdentifier = 31;

    /// <summary>The lists the scaling syntax carries when the colour planes are not all full size.</summary>
    private const int ScalingListsNarrow = 8;

    /// <summary>The lists the scaling syntax carries for 4:4:4 video.</summary>
    private const int ScalingListsWide = 12;

    /// <summary>The chroma format of 4:2:0 video, which a set that does not say has.</summary>
    private const int DefaultChromaFormat = 1;

    /// <summary>The chroma format of 4:4:4 video.</summary>
    private const int ChromaFormat444 = 3;

    /// <summary>The bits of the profile and of the level.</summary>
    private const int ProfileBits = 8;

    /// <summary>The bits of the constraint flags and the reserved bits.</summary>
    private const int ConstraintBits = 8;

    /// <summary>The offset added to the coded size of the frame number and picture order count fields.</summary>
    private const int FieldBitsBase = 4;

    /// <summary>The offset of the coded bit depth fields.</summary>
    private const int BitDepthBase = 8;

    /// <summary>The most bits a sample may have.</summary>
    private const int MaximumBitDepth = 14;

    /// <summary>The most bits of a frame number or low picture order count.</summary>
    private const int MaxFieldBits = 16;

    /// <summary>The most entries in the cycle of picture order offsets.</summary>
    private const int MaxCycle = 255;

    /// <summary>The largest picture size in macroblocks along one side that this reader accepts.</summary>
    private const int MaxSizeInMacroblocks = 1_024;

    /// <summary>The value of the aspect ratio indicator that says the aspect ratio follows as two numbers.</summary>
    private const int ExtendedSampleAspectRatio = 255;

    /// <summary>The bits of the two parts of an extended aspect ratio.</summary>
    private const int SampleAspectRatioBits = 32;

    /// <summary>The bits of the video format and range flag, before the colour description flag.</summary>
    private const int VideoFormatBits = 4;

    /// <summary>The bits of the three colour description numbers.</summary>
    private const int ColourDescriptionBits = 24;

    /// <summary>The bits of the timing information numbers and flag.</summary>
    private const int TimingBits = 65;

    /// <summary>The most bits skipped in one step.</summary>
    private const int SkipStep = 32;

    /// <summary>The bits of the scales of a hypothetical reference decoder.</summary>
    private const int HypotheticalReferenceDecoderScaleBits = 8;

    /// <summary>The bits of the four delay lengths of a hypothetical reference decoder.</summary>
    private const int HypotheticalReferenceDecoderLengthBits = 20;

    /// <summary>The numbers of the bitstream restriction that come before the reorder count.</summary>
    private const int RestrictionNumbers = 4;

    /// <summary>The picture order count type that codes the low bits of the count.</summary>
    private const int PictureOrderCountLeastSignificantBitsType = 0;

    /// <summary>The picture order count type that derives the count from a cycle of offsets.</summary>
    private const int PictureOrderCountCycleType = 1;

    /// <summary>The profile numbers whose sets carry the chroma format, bit depths and scaling lists.</summary>
    private static readonly int[] HighProfiles = [100, 110, 122, 244, 44, 83, 86, 118, 128, 138, 139, 134, 135];

    /// <summary>Reads a sequence parameter set.</summary>
    /// <param name="rawByteSequencePayload">The payload of the NAL unit, without its header and emulation prevention bytes.</param>
    /// <returns>The set.</returns>
    /// <exception cref="InvalidDataException">The set is damaged.</exception>
    internal static H264SequenceParameterSet Read(ReadOnlySpan<byte> rawByteSequencePayload)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        var profile = (int)reader.Read(ProfileBits);
        reader.Skip(ConstraintBits);
        var level = (int)reader.Read(ProfileBits);
        var identifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var colour = Array.IndexOf(HighProfiles, profile) >= 0 ? ReadColour(ref reader) : new H264Colour(DefaultChromaFormat, false, BitDepthBase, BitDepthBase, false, null);
        var log2MaxFrameNumber = FieldBitsBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var pictureOrderCount = ReadPictureOrderCount(ref reader);
        var maxReferenceFrames = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var gaps = reader.ReadBit();
        var width = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var height = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var frameMacroblocksOnly = reader.ReadBit();
        var macroblockAdaptiveFrameField = !frameMacroblocksOnly && reader.ReadBit();
        var direct8x8 = reader.ReadBit();
        var crop = reader.ReadBit() ? ReadCrop(ref reader) : default;
        var reorder = reader.ReadBit() ? ReadVideoUsabilityInformation(ref reader) : -1;
        var sequenceParameterSet = new H264SequenceParameterSet(
            profile,
            level,
            identifier,
            colour.Format,
            colour.SeparatePlanes,
            colour.DepthLuma,
            colour.DepthChroma,
            colour.Bypass,
            colour.Scaling,
            log2MaxFrameNumber,
            pictureOrderCount,
            maxReferenceFrames,
            gaps,
            width,
            height,
            frameMacroblocksOnly,
            macroblockAdaptiveFrameField,
            direct8x8,
            crop,
            reorder);
        Validate(sequenceParameterSet, reader.IsOverrun);
        return sequenceParameterSet;
    }

    /// <summary>Reads the four cropping offsets.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The crop.</returns>
    private static VideoCrop ReadCrop(ref MostSignificantBitReader reader)
    {
        var left = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var right = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var top = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var bottom = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        return new(left, right, top, bottom);
    }

    /// <summary>Reads the colour format, bit depths and scaling lists that the high profiles carry.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>What was read.</returns>
    private static H264Colour ReadColour(ref MostSignificantBitReader reader)
    {
        var format = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var separate = format == ChromaFormat444 && reader.ReadBit();
        var depthLuma = BitDepthBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var depthChroma = BitDepthBase + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var bypass = reader.ReadBit();
        var scaling = reader.ReadBit() ? H264ScalingLists.Read(ref reader, format != ChromaFormat444 ? ScalingListsNarrow : ScalingListsWide, null) : null;
        return new(format, separate, depthLuma, depthChroma, bypass, scaling);
    }

    /// <summary>Checks the values of a set.</summary>
    /// <param name="sequenceParameterSet">The set.</param>
    /// <param name="overrun">Whether the bits ran out.</param>
    /// <exception cref="InvalidDataException">A value is out of range.</exception>
    private static void Validate(H264SequenceParameterSet sequenceParameterSet, bool overrun)
    {
        if (overrun || sequenceParameterSet.Identifier > MaxIdentifier || sequenceParameterSet.Log2MaxFrameNumber > MaxFieldBits
            || sequenceParameterSet.ChromaFormat > ChromaFormat444 || sequenceParameterSet.BitDepthLuma > MaximumBitDepth
            || sequenceParameterSet.BitDepthChroma > MaximumBitDepth || !HasValidSize(sequenceParameterSet))
        {
            throw new InvalidDataException("An H.264 sequence parameter set is damaged.");
        }
    }

    /// <summary>Checks that the picture is within the decoder's size limit and that its cropping leaves some of it, as clause 7.4.2.1.1 of ITU-T H.264 requires.</summary>
    /// <param name="sequenceParameterSet">The set.</param>
    /// <returns>Whether the size is valid and the cropped picture has a width and height.</returns>
    private static bool HasValidSize(H264SequenceParameterSet sequenceParameterSet)
    {
        var crop = sequenceParameterSet.Crop;
        return sequenceParameterSet.WidthInMacroblocks <= MaxSizeInMacroblocks && sequenceParameterSet.HeightInMapUnits <= MaxSizeInMacroblocks
            && crop is { Left: >= 0, Right: >= 0, Top: >= 0, Bottom: >= 0 }
            && sequenceParameterSet.CropUnitX * ((long)crop.Left + crop.Right) < (long)sequenceParameterSet.WidthInMacroblocks * H264Picture.LumaSize
            && sequenceParameterSet.CropUnitY * ((long)crop.Top + crop.Bottom) < (long)sequenceParameterSet.HeightInMacroblocks * H264Picture.LumaSize;
    }

    /// <summary>Reads the picture order count settings.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="InvalidDataException">The settings are damaged.</exception>
    private static H264PictureOrderCountSettings ReadPictureOrderCount(ref MostSignificantBitReader reader)
    {
        var type = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (type == PictureOrderCountLeastSignificantBitsType)
        {
            return new(type, FieldBitsBase + (int)ExponentialGolomb.ReadUnsigned(ref reader), false, 0, 0, []);
        }

        if (type != PictureOrderCountCycleType)
        {
            return new(type, 0, false, 0, 0, []);
        }

        var alwaysZero = reader.ReadBit();
        var nonReference = ExponentialGolomb.ReadSigned(ref reader);
        var topToBottom = ExponentialGolomb.ReadSigned(ref reader);
        var count = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (count > MaxCycle)
        {
            throw new InvalidDataException("An H.264 sequence parameter set is damaged.");
        }

        var offsets = new int[count];
        for (var index = 0; index < count; index++)
        {
            offsets[index] = ExponentialGolomb.ReadSigned(ref reader);
        }

        return new(type, 0, alwaysZero, nonReference, topToBottom, offsets);
    }

    /// <summary>Reads the video usability information and keeps the number of pictures that may be reordered.</summary>
    /// <param name="reader">The bits.</param>
    /// <returns>The most pictures that precede a picture in decoding order and follow it in output order, or -1 when the information does not say.</returns>
    private static int ReadVideoUsabilityInformation(ref MostSignificantBitReader reader)
    {
        SkipPictureFormat(ref reader);
        if (reader.ReadBit())
        {
            Skip(ref reader, TimingBits);
        }

        var hasNetworkAbstractionLayerBufferingParameters = reader.ReadBit();
        if (hasNetworkAbstractionLayerBufferingParameters)
        {
            SkipHypotheticalReferenceDecoder(ref reader);
        }

        var hasVideoCodingLayerBufferingParameters = reader.ReadBit();
        if (hasVideoCodingLayerBufferingParameters)
        {
            SkipHypotheticalReferenceDecoder(ref reader);
        }

        if (hasNetworkAbstractionLayerBufferingParameters || hasVideoCodingLayerBufferingParameters)
        {
            reader.Skip(1);
        }

        reader.Skip(1);
        if (!reader.ReadBit())
        {
            return -1;
        }

        reader.Skip(1);
        for (var index = 0; index < RestrictionNumbers; index++)
        {
            _ = ExponentialGolomb.ReadUnsigned(ref reader);
        }

        var reorder = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        _ = ExponentialGolomb.ReadUnsigned(ref reader);
        return reorder;
    }

    /// <summary>Skips the first part of the video usability information: the aspect ratio, overscan, video signal and chroma location.</summary>
    /// <param name="reader">The bits.</param>
    private static void SkipPictureFormat(ref MostSignificantBitReader reader)
    {
        if (reader.ReadBit() && reader.Read(ProfileBits) == ExtendedSampleAspectRatio)
        {
            reader.Skip(SampleAspectRatioBits);
        }

        if (reader.ReadBit())
        {
            reader.Skip(1);
        }

        if (reader.ReadBit())
        {
            reader.Skip(VideoFormatBits);
            if (reader.ReadBit())
            {
                reader.Skip(ColourDescriptionBits);
            }
        }

        if (!reader.ReadBit())
        {
            return;
        }

        _ = ExponentialGolomb.ReadUnsigned(ref reader);
        _ = ExponentialGolomb.ReadUnsigned(ref reader);
    }

    /// <summary>Skips hypothetical reference decoder parameters.</summary>
    /// <param name="reader">The bits.</param>
    private static void SkipHypotheticalReferenceDecoder(ref MostSignificantBitReader reader)
    {
        var count = (int)ExponentialGolomb.ReadUnsigned(ref reader) + 1;
        reader.Skip(HypotheticalReferenceDecoderScaleBits);
        for (var index = 0; index < count && !reader.IsOverrun; index++)
        {
            _ = ExponentialGolomb.ReadUnsigned(ref reader);
            _ = ExponentialGolomb.ReadUnsigned(ref reader);
            reader.Skip(1);
        }

        reader.Skip(HypotheticalReferenceDecoderLengthBits);
    }

    /// <summary>Skips bits of any number.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="bits">The number of bits.</param>
    private static void Skip(ref MostSignificantBitReader reader, int bits)
    {
        while (bits > 0)
        {
            var step = Math.Min(bits, SkipStep);
            reader.Skip(step);
            bits -= step;
        }
    }
}
