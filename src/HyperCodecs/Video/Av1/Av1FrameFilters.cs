// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Video.Av1;

/// <summary>Reads quantizer and post-processing controls and validates that unsupported filters are inactive.</summary>
internal static class Av1FrameFilters
{
    /// <summary>The width of the base quantizer.</summary>
    private const int QuantizerBits = 8;

    /// <summary>The width of one luma loop-filter level.</summary>
    private const int FilterLevelBits = 6;

    /// <summary>The number of loop-filter mode deltas.</summary>
    private const int ModeDeltas = 2;

    /// <summary>The number of loop-filter reference deltas, including intra prediction.</summary>
    private const int ReferenceDeltas = Av1InterFrame.Count + 1;

    /// <summary>The width of the loop-filter sharpness field.</summary>
    private const int SharpnessBits = 3;

    /// <summary>The width of the CDEF damping and strength-count fields.</summary>
    private const int ConstrainedDirectionalEnhancementFilterOptionBits = 2;

    /// <summary>The combined width of the primary and secondary CDEF strength.</summary>
    private const int ConstrainedDirectionalEnhancementFilterStrengthBits = 6;

    /// <summary>The width of the per-plane loop-restoration type.</summary>
    private const int RestorationBits = 2;

    /// <summary>Consumes the one-tile geometry and reads transform and filter flags.</summary>
    /// <param name="bits">The fields before the tile quantizer.</param>
    /// <param name="sequence">The sequence post-processing flags.</param>
    /// <param name="picture">The picture classification.</param>
    /// <param name="control">The frame tool flags.</param>
    /// <returns>The flags needed for transforming a decoded tile.</returns>
    internal static Av1StillFrame Read(ref MostSignificantBitReader bits, in Av1VideoSequence sequence, Av1FramePicture picture, Av1FrameControl control)
    {
        bits.Skip(1); // Both tile spacings infer one tile from one superblock.
        var quantizer = ReadQuantizer(ref bits);
        var selectTransform = quantizer != 0 && ReadLossyTools(ref bits, sequence);
        if (!picture.Intra)
        {
            Av1Syntax.Reject(ref bits, bits.ReadBit(), "Managed AV1 video decoding does not implement compound reference selection.");
            if ((sequence.Tools & Av1VideoTools.WarpedMotion) != 0 && !picture.ErrorResilient)
            {
                bits.Skip(1); // Warped motion is only selected with neighbouring motion vectors.
            }
        }

        bits.Skip(1); // The reduced transform set does not affect skipped or zero-residual blocks.
        if (!picture.Intra)
        {
            CheckGlobalMotion(ref bits);
        }

        Av1Syntax.Check(ref bits);
        return new(0, quantizer, selectTransform, control.ScreenTools, control.UpdateCumulativeDistributionFunction);
    }

    /// <summary>Reads the base quantizer and rejects per-block quantization or segmentation.</summary>
    /// <param name="bits">The raw quantizer and segmentation fields.</param>
    /// <returns>The base quantizer.</returns>
    private static int ReadQuantizer(ref MostSignificantBitReader bits)
    {
        var quantizer = (int)bits.Read(QuantizerBits);
        var delta = bits.ReadBit() ? bits.ReadSigned(FilterLevelBits + 1) : 0;
        var unsupported = delta != 0 || bits.ReadBit() || bits.ReadBit() || (quantizer != 0 && bits.ReadBit());
        Av1Syntax.Reject(ref bits, unsupported, "Managed AV1 video decoding does not implement quantizer deltas, matrices or segmentation.");
        return quantizer;
    }

    /// <summary>Consumes filter controls that are not signalled in a lossless picture.</summary>
    /// <param name="bits">The raw filter and transform-size fields.</param>
    /// <param name="sequence">The sequence post-processing flags.</param>
    /// <returns>Whether transform sizes are selected per block.</returns>
    private static bool ReadLossyTools(ref MostSignificantBitReader bits, in Av1VideoSequence sequence)
    {
        ReadLoopFilter(ref bits);
        if ((sequence.Tools & Av1VideoTools.ConstrainedDirectionalEnhancementFilter) != 0)
        {
            ReadConstrainedDirectionalEnhancementFilter(ref bits);
        }

        var restoration = (sequence.Tools & Av1VideoTools.Restoration) != 0 && bits.Read(RestorationBits) != 0;
        Av1Syntax.Reject(ref bits, restoration, "Managed AV1 video decoding does not implement loop restoration.");
        return bits.ReadBit();
    }

    /// <summary>Reads luma loop-filter levels and consumes delta updates when filtering is inactive.</summary>
    /// <param name="bits">The raw loop-filter fields.</param>
    private static void ReadLoopFilter(ref MostSignificantBitReader bits)
    {
        Av1Syntax.Reject(ref bits, bits.Read(FilterLevelBits + FilterLevelBits) != 0, "Managed AV1 video decoding does not implement deblocking.");
        bits.Skip(SharpnessBits);
        if (bits.ReadBit() && bits.ReadBit())
        {
            for (var index = 0; index < ReferenceDeltas + ModeDeltas; index++)
            {
                if (bits.ReadBit())
                {
                    bits.Skip(FilterLevelBits + 1);
                }
            }
        }
    }

    /// <summary>Validates that all signalled directional filter strengths are zero.</summary>
    /// <param name="bits">The raw CDEF fields.</param>
    private static void ReadConstrainedDirectionalEnhancementFilter(ref MostSignificantBitReader bits)
    {
        bits.Skip(ConstrainedDirectionalEnhancementFilterOptionBits);
        Av1Syntax.Reject(ref bits, bits.Read(ConstrainedDirectionalEnhancementFilterOptionBits) != 0, "Managed AV1 video decoding does not implement per-block CDEF strength selection.");
        Av1Syntax.Reject(ref bits, bits.Read(ConstrainedDirectionalEnhancementFilterStrengthBits) != 0, "Managed AV1 video decoding does not implement CDEF filtering.");
    }

    /// <summary>Reads the global motion switches, requiring identity for every reference.</summary>
    /// <param name="bits">The raw global-motion flags.</param>
    private static void CheckGlobalMotion(ref MostSignificantBitReader bits)
    {
        for (var reference = 0; reference < Av1InterFrame.Count; reference++)
        {
            Av1Syntax.Reject(ref bits, bits.ReadBit(), "Managed AV1 video decoding supports identity global motion.");
        }
    }
}
