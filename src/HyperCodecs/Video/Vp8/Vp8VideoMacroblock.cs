// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Reconstructs a macroblock and reports the mode needed by subsequent prediction and filtering.</summary>
internal static class Vp8VideoMacroblock
{
    /// <summary>The offset of the Cb contexts after the luma contexts.</summary>
    private const int ChromaUContext = Vp8Modes.BlocksPerEdge;

    /// <summary>The offset of the Cr contexts after the Cb contexts.</summary>
    private const int ChromaVContext = ChromaUContext + (Vp8Modes.BlocksPerEdge >> 1);

    /// <summary>The total number of Y, Cb and Cr contexts before the Walsh context.</summary>
    private const int PlaneContexts = Vp8Macroblock.CoefficientContextCount - 1;

    /// <summary>The loop-filter adjustment index for intra 4×4.</summary>
    private const int FilterIntra = 0;

    /// <summary>The loop-filter adjustment index for zero motion.</summary>
    private const int FilterZero = 1;

    /// <summary>The loop-filter adjustment index for whole-block nonzero motion.</summary>
    private const int FilterInferred = 2;

    /// <summary>The loop-filter adjustment index for split motion.</summary>
    private const int FilterSplit = 3;

    /// <summary>Reads the macroblock mode and combines its prediction with the coefficient tokens.</summary>
    /// <param name="control">The reader for the frame's control partition.</param>
    /// <param name="tokens">The coefficient token reader for the current row.</param>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="entropy">The current frame's adaptive probabilities.</param>
    /// <param name="header">The frame-wide compressed header values.</param>
    /// <param name="quantization">The dequantization multipliers for the active segment.</param>
    /// <returns>The metadata for the reconstructed block.</returns>
    internal static Vp8MacroblockResult Decode(
        scoped ref Vp8Boolean control,
        scoped ref Vp8Boolean tokens,
        scoped Vp8MacroblockInput input,
        scoped Vp8VideoEntropy entropy,
        in Vp8VideoFrameHeader header,
        Vp8Quantization quantization)
    {
        var skip = header.SkipProbability >= 0 && control.Read(header.SkipProbability) != 0;
        var prediction = !header.Key && control.Read(header.Inter.Intra) != 0
            ? PredictInter(ref control, input, entropy.Motion, header)
            : PredictIntra(ref control, input, entropy, header.Key);
        var nonzero = DecodeResidue(ref tokens, entropy.Coefficients, input, quantization, prediction, skip);
        return new(prediction.Motion, prediction.FilterMode, (!skip && nonzero) || !prediction.Walsh);
    }

    /// <summary>Builds luma and chroma prediction from the decoded boundaries.</summary>
    /// <param name="control">The reader for the frame's control partition.</param>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="entropy">The current frame's adaptive probabilities.</param>
    /// <param name="key">Whether the frame is independently coded.</param>
    /// <returns>The mode and coefficient layout of the intra prediction.</returns>
    private static Vp8VideoPrediction PredictIntra(
        scoped ref Vp8Boolean control,
        scoped Vp8MacroblockInput input,
        scoped Vp8VideoEntropy entropy,
        bool key)
    {
        var luma = Vp8VideoModes.ReadLuma(ref control, entropy, input.Context, key);
        var chroma = Vp8VideoModes.ReadChroma(ref control, entropy, key);
        var independent = luma == Vp8BlockMode.Subblocks;
        if (!independent)
        {
            Vp8IntraPrediction.Predict(input.Planes.Luma, input.Block, luma);
        }

        var area = ChromaBlock(input);
        Vp8IntraPrediction.Predict(input.Planes.ChromaBlue, area, chroma);
        Vp8IntraPrediction.Predict(input.Planes.ChromaRed, area, chroma);
        input.MotionEdges.Set(default);
        return new(default, !independent, independent, independent ? FilterIntra : -1);
    }

    /// <summary>Selects the reference frame and reconstructs motion-compensated prediction.</summary>
    /// <param name="control">The reader for the frame's control partition.</param>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="probabilities">The active boolean probability table.</param>
    /// <param name="header">The frame-wide compressed header values.</param>
    /// <returns>The reference motion and filter mode for the reconstructed block.</returns>
    private static Vp8VideoPrediction PredictInter(
        scoped ref Vp8Boolean control,
        scoped Vp8MacroblockInput input,
        scoped ReadOnlySpan<byte> probabilities,
        in Vp8VideoFrameHeader header)
    {
        var reference = ReadReference(ref control, header.Inter);
        var choice = Vp8MotionContext.Read(ref control, input.MotionNeighbors, reference, header.References);
        var source = input.Picture.Reference(reference);
        if (choice.Mode == Vp8InterMode.Split)
        {
            return PredictSplit(ref control, input, probabilities, choice.Best, reference, source, header.Version);
        }

        var vector = ReadVector(ref control, input, probabilities, choice);
        input.MotionEdges.Set(vector);
        Vp8InterPrediction.Whole(source, input.Planes, input.Block, vector, header.Version);
        var mode = choice.Mode == Vp8InterMode.Zero ? FilterZero : FilterInferred;
        return new(new(reference, vector, choice.Mode), true, false, mode);
    }

    /// <summary>Decodes subblock motion vectors and reconstructs their reference predictions.</summary>
    /// <param name="control">The reader for the frame's control partition.</param>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="probabilities">The active boolean probability table.</param>
    /// <param name="best">The base motion predictor in eighth-sample units.</param>
    /// <param name="reference">The reference frame selector.</param>
    /// <param name="source">The reference samples.</param>
    /// <param name="version">The coded VP8 feature version.</param>
    /// <returns>The retained mode and final vector of the split prediction.</returns>
    private static Vp8VideoPrediction PredictSplit(
        scoped ref Vp8Boolean control,
        scoped Vp8MacroblockInput input,
        scoped ReadOnlySpan<byte> probabilities,
        Vp8MotionVector best,
        Vp8Reference reference,
        scoped Vp8Planes source,
        int version)
    {
        Span<Vp8MotionVector> vectors = stackalloc Vp8MotionVector[Vp8Coefficients.BlockSize];
        var baseVector = Vp8MotionContext.Clamp(best, input.Block, input.Planes.LumaRows);
        Vp8SplitMotion.Read(ref control, probabilities, baseVector, input.MotionEdges, vectors);
        Vp8InterPrediction.Split(source, input.Planes, input.Block, vectors, version);
        input.MotionEdges.SetSplit(vectors);
        return new(new(reference, vectors[^1], Vp8InterMode.Split), false, false, FilterSplit);
    }

    /// <summary>Resolves a whole-block motion vector and limits it to the prediction margin.</summary>
    /// <param name="control">The reader for the frame's control partition.</param>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="probabilities">The active boolean probability table.</param>
    /// <param name="choice">The motion prediction mode and its available vectors.</param>
    /// <returns>The chosen motion vector after clamping.</returns>
    private static Vp8MotionVector ReadVector(
        scoped ref Vp8Boolean control,
        scoped Vp8MacroblockInput input,
        scoped ReadOnlySpan<byte> probabilities,
        Vp8MotionChoice choice)
    {
        var rows = input.Planes.LumaRows;
        var block = input.Block;
        return choice.Mode switch
        {
            Vp8InterMode.Nearest => Vp8MotionContext.Clamp(choice.Nearest, block, rows),
            Vp8InterMode.Near => Vp8MotionContext.Clamp(choice.Near, block, rows),
            Vp8InterMode.New => Vp8MotionContext.Clamp(choice.Best, block, rows).Add(Vp8MotionCoding.Read(ref control, probabilities)),
            _ => default,
        };
    }

    /// <summary>Reads the last, golden or alternate reference selector.</summary>
    /// <param name="control">The reader for the frame's control partition.</param>
    /// <param name="probabilities">The active boolean probability table.</param>
    /// <returns>The selected frame reference.</returns>
    private static Vp8Reference ReadReference(scoped ref Vp8Boolean control, Vp8InterProbabilities probabilities)
    {
        if (control.Read(probabilities.Last) == 0)
        {
            return Vp8Reference.Last;
        }

        return control.Read(probabilities.Golden) == 0 ? Vp8Reference.Golden : Vp8Reference.Alternate;
    }

    /// <summary>Decodes transform coefficients and adds their residuals to the prediction.</summary>
    /// <param name="tokens">The coefficient token reader for the current row.</param>
    /// <param name="probabilities">The active boolean probability table.</param>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="quantization">The dequantization multipliers for the active segment.</param>
    /// <param name="prediction">The decoded predictor and the expected residual layout.</param>
    /// <param name="skip">Whether the macroblock coefficient tokens are absent.</param>
    /// <returns>Whether any nonzero coefficients were decoded.</returns>
    private static bool DecodeResidue(
        scoped ref Vp8Boolean tokens,
        scoped ReadOnlySpan<byte> probabilities,
        scoped Vp8MacroblockInput input,
        Vp8Quantization quantization,
        in Vp8VideoPrediction prediction,
        bool skip)
    {
        var neighbors = input.Context;
        if (skip && !prediction.IntraSubblocks)
        {
            // Split motion has no Walsh block, so its neighbors retain that separate context.
            var length = prediction.Walsh ? Vp8Macroblock.CoefficientContextCount : PlaneContexts;
            neighbors.TopCoefficients[..length].Clear();
            neighbors.LeftCoefficients[..length].Clear();
            return false;
        }

        var planes = input.Planes;
        var luma = input.Block;
        Span<short> walshCoefficients = stackalloc short[Vp8Coefficients.BlockSize];
        var nonzero = prediction.Walsh && Vp8Macroblock.ReadWalsh(ref tokens, probabilities, quantization, neighbors, walshCoefficients, skip);
        var lumaCoding = new Vp8CoefficientCoding(
            prediction.Walsh ? Vp8Coefficients.LumaWithWalsh : Vp8Coefficients.Luma,
            quantization.LumaConstantCoefficient,
            quantization.LumaRemainingCoefficients);
        var region = new Vp8ResidualRegion(
            planes.Luma,
            luma,
            lumaCoding,
            neighbors.TopCoefficients[..ChromaUContext],
            neighbors.LeftCoefficients[..ChromaUContext],
            prediction.Walsh ? walshCoefficients : [],
            prediction.IntraSubblocks ? neighbors.Subblocks : []);
        nonzero |= Vp8Residual.Decode(ref tokens, probabilities, region, skip);

        var chroma = ChromaBlock(input);
        var coding = new Vp8CoefficientCoding(Vp8Coefficients.Chroma, quantization.ChromaConstantCoefficient, quantization.ChromaRemainingCoefficients);
        nonzero |= Vp8Residual.Decode(ref tokens, probabilities, Vp8Macroblock.ChromaRegion(planes.ChromaBlue, chroma, coding, neighbors, ChromaUContext), skip);
        nonzero |= Vp8Residual.Decode(ref tokens, probabilities, Vp8Macroblock.ChromaRegion(planes.ChromaRed, chroma, coding, neighbors, ChromaVContext), skip);
        return nonzero;
    }

    /// <summary>Maps the luma rectangle to the corresponding 4:2:0 chroma rectangle.</summary>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <returns>The matching block in the subsampled chroma plane.</returns>
    private static Vp8Block ChromaBlock(scoped Vp8MacroblockInput input)
    {
        var luma = input.Block;
        return new(luma.X >> 1, luma.Y >> 1, luma.Edge >> 1, input.Planes.ChromaStride);
    }

    /// <summary>The prediction metadata needed for coefficient decoding and filtering.</summary>
    /// <param name="Motion">The retained motion reference and selected vector.</param>
    /// <param name="Walsh">Whether luma DC uses a separate Walsh transform.</param>
    /// <param name="IntraSubblocks">Whether luma prediction is selected separately per 4×4 block.</param>
    /// <param name="FilterMode">The prediction-specific loop-filter adjustment index.</param>
    private readonly record struct Vp8VideoPrediction(Vp8MotionBlock Motion, bool Walsh, bool IntraSubblocks, int FilterMode);
}
