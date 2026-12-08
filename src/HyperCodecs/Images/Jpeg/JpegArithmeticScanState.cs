// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The probability bins shared by table and the average prediction state kept per component.</summary>
/// <param name="differenceProbabilities">The mutable average probability bins.</param>
/// <param name="coefficientProbabilities">The mutable detail probability bins.</param>
/// <param name="predictors">The preceding average coefficient of each component.</param>
/// <param name="contexts">The preceding average difference class of each component.</param>
/// <param name="conditioning">The active average and detail conditioning values.</param>
internal readonly ref struct JpegArithmeticScanState(
    Span<byte> differenceProbabilities,
    Span<byte> coefficientProbabilities,
    Span<int> predictors,
    Span<int> contexts,
    ReadOnlySpan<JpegArithmeticCondition> conditioning)
{
    /// <summary>The average probability bins in table order.</summary>
    private readonly Span<byte> _differenceProbabilities = differenceProbabilities;

    /// <summary>The detail probability bins in table order.</summary>
    private readonly Span<byte> _coefficientProbabilities = coefficientProbabilities;

    /// <summary>The preceding average coefficient in component order.</summary>
    private readonly Span<int> _predictors = predictors;

    /// <summary>The preceding average difference class in component order.</summary>
    private readonly Span<int> _contexts = contexts;

    /// <summary>The current conditioning parameters by destination.</summary>
    private readonly ReadOnlySpan<JpegArithmeticCondition> _conditioning = conditioning;

    /// <summary>Reconstructs a component block with the scan's selected table destinations.</summary>
    /// <param name="state">The current probability tables and average predictors.</param>
    /// <param name="reader">The current arithmetic entropy stream.</param>
    /// <param name="selector">The component and its average and detail selectors.</param>
    /// <param name="block">The previously cleared destination coefficient block.</param>
    internal static void ReadBlock(
        scoped JpegArithmeticScanState state,
        scoped ref JpegArithmeticReader reader,
        JpegDiscreteCosineTransformSelector selector,
        scoped Span<int> block)
    {
        var (component, constantCoefficientTable, remainingCoefficientsTable) = selector;
        remainingCoefficientsTable -= JpegHuffman.TablesPerClass;
        var differenceProbabilities = state._differenceProbabilities.Slice(constantCoefficientTable * JpegArithmeticCoefficients.AverageBins, JpegArithmeticCoefficients.AverageBins);
        var coefficientProbabilities = state._coefficientProbabilities.Slice(
            remainingCoefficientsTable * JpegArithmeticCoefficients.DetailBins,
            JpegArithmeticCoefficients.DetailBins);
        var coefficient = JpegArithmeticCoefficients.ReadAverage(
            ref reader,
            differenceProbabilities,
            state._conditioning[constantCoefficientTable],
            state._predictors[component],
            ref state._contexts[component]);
        block[0] = coefficient;
        state._predictors[component] = coefficient;
        JpegArithmeticCoefficients.ReadDetail(ref reader, coefficientProbabilities, state._conditioning[remainingCoefficientsTable].MagnitudeContextThreshold, block);
    }

    /// <summary>Clears the probability bins and average predictors at a scan or restart boundary.</summary>
    internal void Reset()
    {
        _differenceProbabilities.Clear();
        _coefficientProbabilities.Clear();
        _predictors.Clear();
        _contexts.Clear();
    }
}
