// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Describes the kind of stream that slices of garbage are decoded in.</summary>
/// <param name="Interlaced">Whether the stream is interlaced.</param>
/// <param name="Mbaff">Whether macroblock pairs may be field or frame coded.</param>
/// <param name="Spatial">Whether B slices predict direct blocks from neighbours.</param>
/// <param name="Partitioned">Whether the slice data is split into partitions.</param>
/// <param name="Format">The colour format: 0 for 4:2:0, 1 for 4:2:2, 2 for 4:4:4, 3 for 4:4:4 as separate planes, 4 for monochrome and 5 for 10 bit 4:2:0.</param>
/// <param name="Tools">The coding tools: the sum of the tool constants.</param>
internal readonly record struct H264GarbageShape(bool Interlaced, bool Mbaff, bool Spatial, bool Partitioned, int Format, int Tools = 0)
{
    /// <summary>The tool of explicit weighted prediction.</summary>
    internal const int ExplicitWeights = 1;

    /// <summary>The tool of implicit weighted bidirectional prediction.</summary>
    internal const int ImplicitWeights = 2;

    /// <summary>The tool of reference pictures that are marked as long-term.</summary>
    internal const int LongTermReferences = 4;

    /// <summary>The tool of intra prediction that is constrained to intra coded neighbours.</summary>
    internal const int ConstrainedIntra = 8;

    /// <summary>The tool of the 8x8 transform.</summary>
    internal const int Transform8x8 = 16;

    /// <summary>The number of combinations of tools.</summary>
    internal const int ToolCount = 32;

    /// <summary>The format of 4:2:2 video.</summary>
    internal const int Chroma422 = 1;

    /// <summary>The format of 4:4:4 video.</summary>
    internal const int Chroma444 = 2;

    /// <summary>The format of 4:4:4 video coded as three separate planes.</summary>
    internal const int SeparatePlanes = 3;

    /// <summary>The format of video without chroma.</summary>
    internal const int Monochrome = 4;

    /// <summary>The format of 10 bit 4:2:0 video.</summary>
    internal const int TenBit = 5;

    /// <summary>The number of formats.</summary>
    internal const int FormatCount = 6;

    /// <summary>The log2 weight denominator of the weight table.</summary>
    private const int WeightDenominator = 2;

    /// <summary>The weighted_bipred_idc of implicit weights.</summary>
    private const int ImplicitIndicator = 2;

    /// <summary>The bit depth of the 10 bit format.</summary>
    private const int TenBits = 10;

    /// <summary>The chroma_format_idc of 4:2:2.</summary>
    private const int ChromaIdc422 = 2;

    /// <summary>The chroma_format_idc of 4:4:4.</summary>
    private const int ChromaIdc444 = 3;

    /// <summary>Makes the picture parameter set of the slice of garbage.</summary>
    /// <param name="arithmetic">Whether the slice data is arithmetic coded.</param>
    /// <returns>The set.</returns>
    internal H264TestPictureParameterSet MakePicture(bool arithmetic)
    {
        var explicitWeights = (Tools & ExplicitWeights) != 0;
        var indicator = (Tools & ImplicitWeights) != 0 ? ImplicitIndicator : 0;
        return new()
        {
            Identifier = 1,
            ContextAdaptiveBinaryArithmeticCoding = arithmetic,
            WeightedPrediction = explicitWeights,
            WeightedBidirectionalPredictionIndicator = explicitWeights ? 1 : indicator,
            ConstrainedIntraPrediction = (Tools & ConstrainedIntra) != 0,
            Extension = (Tools & Transform8x8) != 0 ? WriteTransform8x8 : null,
        };
    }

    /// <summary>Makes the weights of the slice of garbage, when the tools have explicit weights.</summary>
    /// <param name="references">The number of reference pictures in each list.</param>
    /// <returns>The table, or <see langword="null"/>.</returns>
    internal H264TestWeightTable? MakeWeights(int references)
    {
        if ((Tools & ExplicitWeights) == 0)
        {
            return null;
        }

        var weights = new H264TestWeight[references];
        for (var index = 0; index < references; index++)
        {
            weights[index] = new(index + 1, index - 1, 1, 1, (index & 1) == 0, true);
        }

        return new(WeightDenominator, WeightDenominator, weights, weights);
    }

    /// <summary>Makes the memory management commands of a reference picture.</summary>
    /// <param name="frame">The frame number of the picture.</param>
    /// <returns>The commands.</returns>
    internal H264TestCommand[] MakeMarking(int frame) =>
        (Tools & LongTermReferences) != 0 && frame > 0 ? [H264TestCommand.SetLongTermIndexCount(frame + 1), H264TestCommand.CurrentToLongTerm(frame)] : [];

    /// <summary>Makes a sequence parameter set of this kind.</summary>
    /// <param name="usesExtendedProfile">Whether the profile must be the extended profile, which has no other chroma formats.</param>
    /// <param name="maximumReferences">The most reference frames.</param>
    /// <returns>The set.</returns>
    internal H264TestSequenceParameterSet MakeSequence(bool usesExtendedProfile, int maximumReferences)
    {
        var set = new H264TestSequenceParameterSet
        {
            FrameMacroblocksOnly = !Interlaced,
            MacroblockAdaptiveFrameField = Mbaff,
            ProfileIndicator = usesExtendedProfile && Format == 0 ? H264TestSequenceParameterSet.ExtendedProfile : H264TestSequenceParameterSet.HighPredictiveProfile,
            MaxReferenceFrames = maximumReferences,
        };
        switch (Format)
        {
            case Chroma422:
                {
                    set.ChromaFormat = ChromaIdc422;
                    break;
                }

            case Chroma444:
                {
                    set.ChromaFormat = ChromaIdc444;
                    break;
                }

            case SeparatePlanes:
                {
                    set.ChromaFormat = ChromaIdc444;
                    set.SeparatePlanes = true;
                    break;
                }

            case Monochrome:
                {
                    set.ChromaFormat = 0;
                    break;
                }

            case TenBit:
                {
                    set.BitDepthLuma = TenBits;
                    set.BitDepthChroma = TenBits;
                    break;
                }

            default:
                {
                    break;
                }
        }

        return set;
    }

    /// <summary>Writes the end of a picture parameter set of the high profiles that turns the 8x8 transform on.</summary>
    /// <param name="bits">The writer.</param>
    private static void WriteTransform8x8(H264BitWriter bits)
    {
        bits.WriteFlag(true);
        bits.WriteFlag(false);
        bits.WriteSignedExponentialGolomb(0);
    }
}
