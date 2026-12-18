// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Reconstructs each block from its prediction and coefficient residue.</summary>
internal static class Vp8Residual
{
    /// <summary>Resolves each subblock in raster order, updating coefficient contexts.</summary>
    /// <param name="bits">The residual partition decoder.</param>
    /// <param name="probabilities">The frame coefficient probabilities.</param>
    /// <param name="plane">The active macroblock component and prediction contexts.</param>
    /// <param name="skip">Whether all coded coefficients are zero.</param>
    /// <returns>Whether any coefficient in this component is nonzero.</returns>
    internal static bool Decode(
        scoped ref Vp8Boolean bits,
        scoped ReadOnlySpan<byte> probabilities,
        scoped Vp8ResidualRegion plane,
        bool skip)
    {
        var blocks = plane.Region.Edge / Vp8Coefficients.Edge;
        Span<short> coefficients = stackalloc short[Vp8Coefficients.BlockSize];
        var nonzero = false;
        for (var y = 0; y < blocks; y++)
        {
            for (var x = 0; x < blocks; x++)
            {
                nonzero |= DecodeBlock(ref bits, probabilities, plane, skip, coefficients, x, y);
            }
        }

        return nonzero;
    }

    /// <summary>Predicts a subblock if needed, then reconstructs its residual signal.</summary>
    /// <param name="bits">The residual partition decoder.</param>
    /// <param name="probabilities">The frame coefficient probabilities.</param>
    /// <param name="plane">The macroblock component and neighboring contexts.</param>
    /// <param name="skip">Whether all coded coefficients are zero.</param>
    /// <param name="coefficients">The sixteen coefficients of scratch space.</param>
    /// <param name="x">The horizontal subblock index.</param>
    /// <param name="y">The vertical subblock index.</param>
    /// <returns>Whether at least one coefficient is nonzero.</returns>
    private static bool DecodeBlock(
        scoped ref Vp8Boolean bits,
        scoped ReadOnlySpan<byte> probabilities,
        scoped Vp8ResidualRegion plane,
        bool skip,
        scoped Span<short> coefficients,
        int x,
        int y)
    {
        var region = plane.Region;
        const int edge = Vp8Coefficients.Edge;
        var block = new Vp8Block(region.X + (x * edge), region.Y + (y * edge), edge, region.Stride);
        var index = (y * Vp8Modes.BlocksPerEdge) + x;
        if (!plane.Modes.IsEmpty)
        {
            Vp8SubblockPrediction.Predict(plane.Pixels, block, region.Y, plane.Modes[index]);
        }

        var end = 0;
        if (!skip)
        {
            end = Vp8Coefficients.Read(ref bits, probabilities, plane.Coding, plane.Top[x] + plane.Left[y], coefficients);
            if (!plane.AverageCoefficients.IsEmpty)
            {
                coefficients[0] = plane.AverageCoefficients[index];
            }

            Vp8Inverse.AddDiscreteCosineTransform(coefficients, end, plane.Pixels, block);
        }

        var present = end == 0 ? (byte)0 : (byte)1;
        plane.Top[x] = present;
        plane.Left[y] = present;
        return present != 0;
    }
}
