// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Reads and reconstructs one VP8 intra macroblock.</summary>
internal static class Vp8Macroblock
{
    /// <summary>The total number of coefficient predictors in each direction.</summary>
    internal const int CoefficientContextCount = WalshContext + 1;

    /// <summary>The predictor count for one chroma component along a macroblock edge.</summary>
    private const int ChromaBlocks = Vp8Modes.BlocksPerEdge >> 1;

    /// <summary>The first predictor for chroma U.</summary>
    private const int UContext = Vp8Modes.BlocksPerEdge;

    /// <summary>The first predictor for chroma V.</summary>
    private const int VContext = UContext + ChromaBlocks;

    /// <summary>The predictor for the luma Walsh block.</summary>
    private const int WalshContext = VContext + ChromaBlocks;

    /// <summary>Reads the current macroblock and reconstructs all three planes.</summary>
    /// <param name="control">The control partition decoder.</param>
    /// <param name="residue">The residual partition decoder.</param>
    /// <param name="frame">The frame decoding parameters.</param>
    /// <param name="probabilities">The frame coefficient probabilities.</param>
    /// <param name="planes">The reconstructed frame planes.</param>
    /// <param name="neighbors">The top and left prediction contexts.</param>
    /// <param name="luma">The current luma block location.</param>
    /// <returns>The macroblock's loop-filter mode and subblock edge flag.</returns>
    internal static Vp8LoopFilterBlock Decode(
        scoped ref Vp8Bool control,
        scoped ref Vp8Bool residue,
        in Vp8KeyHeader frame,
        scoped ReadOnlySpan<byte> probabilities,
        scoped Vp8Planes planes,
        scoped Vp8NeighborState neighbors,
        Vp8Block luma)
    {
        var skip = frame.SkipProbability >= 0 && control.Read(frame.SkipProbability) != 0;
        var lumaMode = Vp8Modes.ReadLuma(ref control, neighbors.TopModes, neighbors.LeftModes, neighbors.Subblocks);
        var chromaMode = Vp8Modes.ReadChroma(ref control);
        var quantization = frame.Quantization;
        var withWalsh = lumaMode != Vp8BlockMode.Subblocks;
        var nonzero = false;
        Span<short> walshCoefficients = stackalloc short[Vp8Coefficients.BlockSize];
        if (withWalsh)
        {
            Vp8IntraPrediction.Predict(planes.Y, luma, lumaMode);
            nonzero = ReadWalsh(ref residue, probabilities, quantization, neighbors, walshCoefficients, skip);
        }

        var lumaCoding = new Vp8CoefficientCoding(withWalsh ? Vp8Coefficients.LumaWithWalsh : Vp8Coefficients.Luma, quantization.LumaConstantCoefficient, quantization.LumaRemainingCoefficients);
        var lumaPlane = new Vp8ResidualRegion(
            planes.Y,
            luma,
            lumaCoding,
            neighbors.TopCoefficients[..UContext],
            neighbors.LeftCoefficients[..UContext],
            withWalsh ? walshCoefficients : [],
            withWalsh ? [] : neighbors.Subblocks);
        nonzero |= Vp8Residual.Decode(ref residue, probabilities, lumaPlane, skip);

        var chroma = new Vp8Block(luma.X >> 1, luma.Y >> 1, luma.Edge >> 1, planes.ChromaStride);
        var chromaCoding = new Vp8CoefficientCoding(Vp8Coefficients.Chroma, quantization.ChromaConstantCoefficient, quantization.ChromaRemainingCoefficients);
        var u = ChromaRegion(planes.U, chroma, chromaCoding, neighbors, UContext);
        var v = ChromaRegion(planes.V, chroma, chromaCoding, neighbors, VContext);
        Vp8IntraPrediction.Predict(u.Pixels, chroma, chromaMode);
        nonzero |= Vp8Residual.Decode(ref residue, probabilities, u, skip);
        Vp8IntraPrediction.Predict(v.Pixels, chroma, chromaMode);
        nonzero |= Vp8Residual.Decode(ref residue, probabilities, v, skip);
        return new(!withWalsh, !withWalsh || nonzero);
    }

    /// <summary>Decodes and inverts the Walsh transform for sixteen luma DC coefficients.</summary>
    /// <param name="bits">The residual partition decoder.</param>
    /// <param name="probabilities">The frame coefficient probabilities.</param>
    /// <param name="quantization">The frame's quantizers.</param>
    /// <param name="neighbors">The nonzero coefficient context.</param>
    /// <param name="walshCoefficients">The luma DC block to fill.</param>
    /// <param name="skip">Whether the macroblock has coefficients.</param>
    /// <returns>Whether the Walsh block has a nonzero coded coefficient.</returns>
    internal static bool ReadWalsh(
        scoped ref Vp8Bool bits,
        scoped ReadOnlySpan<byte> probabilities,
        Vp8Quantization quantization,
        scoped Vp8NeighborState neighbors,
        scoped Span<short> walshCoefficients,
        bool skip)
    {
        var end = 0;
        if (!skip)
        {
            var coding = new Vp8CoefficientCoding(Vp8Coefficients.Walsh, quantization.WalshConstantCoefficient, quantization.WalshRemainingCoefficients);
            end = Vp8Coefficients.Read(ref bits, probabilities, coding, neighbors.TopCoefficients[WalshContext] + neighbors.LeftCoefficients[WalshContext], walshCoefficients);
            Vp8Inverse.Walsh(walshCoefficients, end);
        }

        var present = end == 0 ? (byte)0 : (byte)1;
        neighbors.TopCoefficients[WalshContext] = present;
        neighbors.LeftCoefficients[WalshContext] = present;
        return present != 0;
    }

    /// <summary>Builds a view of one chroma macroblock and its coefficient context.</summary>
    /// <param name="pixels">The chroma plane.</param>
    /// <param name="block">The active block in that plane.</param>
    /// <param name="coding">The chroma quantization and probability context.</param>
    /// <param name="neighbors">The complete predictor buffers.</param>
    /// <param name="offset">The predictor offset of the chroma component.</param>
    /// <returns>The chroma plane view.</returns>
    internal static Vp8ResidualRegion ChromaRegion(Span<byte> pixels, Vp8Block block, Vp8CoefficientCoding coding, Vp8NeighborState neighbors, int offset) =>
        new(pixels, block, coding, neighbors.TopCoefficients.Slice(offset, ChromaBlocks), neighbors.LeftCoefficients.Slice(offset, ChromaBlocks), [], []);
}
