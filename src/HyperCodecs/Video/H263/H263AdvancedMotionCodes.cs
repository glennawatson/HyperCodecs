// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Codes the differentially represented vectors of Annex F macroblocks.</summary>
internal static class H263AdvancedMotionCodes
{
    /// <summary>Reads a macroblock's transmitted vectors, with zero prediction for intra or skipped blocks.</summary>
    /// <param name="bits">The reader at the first transmitted vector.</param>
    /// <param name="macroblock">The mode that decides which vectors are present.</param>
    /// <param name="neighbours">The available differential predictors.</param>
    /// <param name="motion">The picture's vector coding rules.</param>
    /// <returns>The four luma displacements, including repetitions of a single vector.</returns>
    internal static H263LumaMotion Read(
        scoped ref MostSignificantBitReader bits,
        H263Macroblock macroblock,
        in H263DifferentialNeighbours neighbours,
        H263PictureMotion motion)
    {
        if (macroblock.IsSkipped || macroblock.IsIntra)
        {
            return default;
        }

        var topLeft = H263Motion.ReadVector(ref bits, PredictTopLeft(neighbours), motion);
        if (!macroblock.HasFourVectors)
        {
            return H263LumaMotion.FromSingle(topLeft);
        }

        var topRight = H263Motion.ReadVector(ref bits, PredictTopRight(neighbours, topLeft), motion);
        var bottomLeft = H263Motion.ReadVector(ref bits, H263Motion.MedianPredictor(neighbours.Left.BottomRight, topLeft, topRight), motion);
        var bottomRight = H263Motion.ReadVector(ref bits, H263Motion.MedianPredictor(bottomLeft, topLeft, topRight), motion);
        return new(topLeft, topRight, bottomLeft, bottomRight);
    }

    /// <summary>Searches the luma regions for one or four displacements.</summary>
    /// <param name="picture">The source picture and reconstructed reference.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="neighbours">The already chosen vectors around the macroblock.</param>
    /// <returns>The four luma vectors, repeating the vector when searched as a macroblock.</returns>
    internal static H263LumaMotion Search(in H263PictureToEncode picture, H263MacroblockPosition position, in H263DifferentialNeighbours neighbours)
    {
        var predictor = PredictTopLeft(neighbours);
        if (!picture.Coding.UsesBlockVectors)
        {
            return H263LumaMotion.FromSingle(H263MotionSearch.Find(picture.Source, picture.RequiredReference, position, predictor, picture.Coding.Motion));
        }

        const int Side = H263AdvancedPrediction.BlockSide;
        var macroblock = H263PredictionBlock.FromMacroblock(position, H263Format.MacroblockSide);
        var topLeft = SearchBlock(picture, new(macroblock.Left, macroblock.Top, Side), predictor);
        var topRight = SearchBlock(picture, new(macroblock.Left + Side, macroblock.Top, Side), PredictTopRight(neighbours, topLeft));
        var bottomLeft = SearchBlock(picture, new(macroblock.Left, macroblock.Top + Side, Side), H263Motion.MedianPredictor(neighbours.Left.BottomRight, topLeft, topRight));
        var bottomRight = SearchBlock(picture, new(macroblock.Left + Side, macroblock.Top + Side, Side), H263Motion.MedianPredictor(bottomLeft, topLeft, topRight));
        return new(topLeft, topRight, bottomLeft, bottomRight);
    }

    /// <summary>Gets the four predictors for writing the chosen block vectors.</summary>
    /// <param name="vectors">The already selected displacements.</param>
    /// <param name="neighbours">The available differential predictors.</param>
    /// <returns>The predictors in transmission order.</returns>
    internal static H263LumaMotion PredictAll(in H263LumaMotion vectors, in H263DifferentialNeighbours neighbours) => new(
        PredictTopLeft(neighbours),
        PredictTopRight(neighbours, vectors.TopLeft),
        H263Motion.MedianPredictor(neighbours.Left.BottomRight, vectors.TopLeft, vectors.TopRight),
        H263Motion.MedianPredictor(vectors.BottomLeft, vectors.TopLeft, vectors.TopRight));

    /// <summary>Finds the predictor for the top left block or for a single whole-macroblock vector.</summary>
    /// <param name="neighbours">The available differential predictors.</param>
    /// <returns>The predicted half-pixel displacement.</returns>
    internal static H263MotionVector PredictTopLeft(in H263DifferentialNeighbours neighbours)
    {
        var left = neighbours.Left.TopRight;
        return H263Motion.MedianPredictor(left, neighbours.Above?.BottomLeft ?? left, neighbours.AboveRight?.BottomLeft ?? left);
    }

    /// <summary>Finds the predictor for the top right block in a four-vector macroblock.</summary>
    /// <param name="neighbours">The available differential predictors.</param>
    /// <param name="topLeft">The current macroblock's first vector.</param>
    /// <returns>The predicted half-pixel displacement.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static H263MotionVector PredictTopRight(in H263DifferentialNeighbours neighbours, H263MotionVector topLeft) =>
        H263Motion.MedianPredictor(topLeft, neighbours.Above?.BottomRight ?? topLeft, neighbours.AboveRight?.BottomLeft ?? topLeft);

    /// <summary>Searches a single luma transform block using its already established predictor.</summary>
    /// <param name="picture">The picture being encoded and its motion options.</param>
    /// <param name="block">The luma region to match.</param>
    /// <param name="predictor">The predictor for the block vector.</param>
    /// <returns>The selected displacement.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static H263MotionVector SearchBlock(in H263PictureToEncode picture, H263PredictionBlock block, H263MotionVector predictor) =>
        H263MotionSearch.Find(picture.Source, picture.RequiredReference, block, predictor, picture.Coding.Motion);
}
