// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Delays rendering an inter macroblock until the next one supplies its right-hand vectors.</summary>
internal static class H263AdvancedMacroblockDecoder
{
    /// <summary>Reconstructs the previous macroblock and reads the current macroblock's residual.</summary>
    /// <param name="bits">The macroblock reader after its motion data.</param>
    /// <param name="picture">The picture parameters and reconstruction surfaces.</param>
    /// <param name="current">The macroblock whose residual is next.</param>
    /// <param name="pending">The previously read inter macroblock waiting for right-hand motion.</param>
    /// <param name="coefficients">The reusable buffer for one inter residual.</param>
    internal static void Read(
        scoped ref MostSignificantBitReader bits,
        in H263PictureReconstruction picture,
        in H263AdvancedMacroblock current,
        ref H263AdvancedMacroblock? pending,
        scoped Span<int> coefficients)
    {
        var (position, macroblock, quantizer, motion, _) = current;
        if (!macroblock.IsIntra)
        {
            H263AdvancedPrediction.ValidateMotion(picture.RequiredReference, position, motion.Vectors, macroblock.HasFourVectors, picture.Header.Motion);
        }

        if (!picture.Header.Motion.UsesAdvancedPrediction)
        {
            ReadUnblended(ref bits, picture, current);
            return;
        }

        Flush(picture, motion.ForOverlap, ref pending, coefficients);
        var options = picture.Header.Options;
        if (macroblock.IsIntra)
        {
            H263PictureRows.ReadResidual(ref bits, picture.Destination, position, macroblock, quantizer, options, picture.History);
            return;
        }

        picture.History?.SkipMacroblock(position.Column);
        if (macroblock.BlockMask != 0)
        {
            H263ResidualBlocks.ReadDeferredInter(ref bits, coefficients, macroblock.BlockMask, quantizer, options);
        }

        pending = current;
    }

    /// <summary>Reconstructs an inter macroblock once the availability of its right neighbour is known.</summary>
    /// <param name="picture">The picture parameters and reconstruction surfaces.</param>
    /// <param name="right">The motion of a same-row, same-segment right neighbour when one exists.</param>
    /// <param name="pending">The deferred macroblock, cleared after reconstruction.</param>
    /// <param name="coefficients">The buffered inter residual.</param>
    internal static void Flush(in H263PictureReconstruction picture, H263LumaMotion? right, ref H263AdvancedMacroblock? pending, scoped Span<int> coefficients)
    {
        if (pending is not { } macroblock)
        {
            return;
        }

        var (position, syntax, _, motion, neighbours) = macroblock;
        H263AdvancedPrediction.Predict(picture.RequiredReference, picture.Destination, position, motion.Vectors, neighbours with { Right = right }, picture.Header.Motion);
        if (syntax.BlockMask != 0)
        {
            H263ResidualBlocks.RenderDeferredInter(picture.Destination, position, coefficients, syntax.BlockMask);
        }

        pending = null;
    }

    /// <summary>Reconstructs a macroblock directly when no right-hand vector is needed.</summary>
    /// <param name="bits">The macroblock reader at the inter residual or intra coefficients.</param>
    /// <param name="picture">The picture and its reference.</param>
    /// <param name="current">The macroblock being reconstructed.</param>
    private static void ReadUnblended(scoped ref MostSignificantBitReader bits, in H263PictureReconstruction picture, in H263AdvancedMacroblock current)
    {
        var (position, macroblock, quantizer, motion, _) = current;
        if (!macroblock.IsIntra)
        {
            picture.History?.SkipMacroblock(position.Column);
            H263AdvancedPrediction.PredictUnblended(picture.RequiredReference, picture.Destination, position, motion.Vectors, macroblock.HasFourVectors, picture.Header.Motion);
        }

        if (macroblock.IsSkipped)
        {
            return;
        }

        H263PictureRows.ReadResidual(ref bits, picture.Destination, position, macroblock, quantizer, picture.Header.Options, picture.History);
    }
}
