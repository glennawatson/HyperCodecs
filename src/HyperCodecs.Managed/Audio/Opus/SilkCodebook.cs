// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>The line spectral frequency codebook for a bandwidth: one for 8 and 12 kHz, and one for 16 kHz.</summary>
/// <param name="Wide"><see langword="true"/> for the 16 kHz codebook.</param>
internal readonly record struct SilkCodebook(bool Wide)
{
    /// <summary>The number of vectors in the first stage.</summary>
    internal const int Count = 32;

    /// <summary>The step of the quantiser of the narrowband and mediumband residual, 0.18 in Q16.</summary>
    private const int NarrowStep = 11_796;

    /// <summary>The step of the quantiser of the wideband residual, 0.15 in Q16.</summary>
    private const int WideStep = 9_830;

    /// <summary>The order of the narrowband and mediumband filter.</summary>
    private const int NarrowOrder = 10;

    /// <summary>The order of the wideband filter.</summary>
    private const int WideOrder = 16;

    /// <summary>Gets the order of the filter the codebook describes.</summary>
    internal int Order => Wide ? WideOrder : NarrowOrder;

    /// <summary>Gets the step of the quantiser of the residual, in Q16.</summary>
    internal int QuantisationStep => Wide ? WideStep : NarrowStep;

    /// <summary>Gets the vectors of the first stage, in Q8.</summary>
    internal ReadOnlySpan<byte> Vectors => Wide ? SilkCodebookTables.WideVectors : SilkCodebookTables.NarrowVectors;

    /// <summary>Gets the inverse cumulative frequencies of the first stage index, for unvoiced then voiced frames.</summary>
    internal ReadOnlySpan<byte> IndexProbabilityTable => Wide ? SilkCodebookTables.WideIndexProbabilityTable : SilkCodebookTables.NarrowIndexProbabilityTable;

    /// <summary>Gets how the second stage is coded for each vector.</summary>
    internal ReadOnlySpan<byte> Select => Wide ? SilkCodebookTables.WideSelect : SilkCodebookTables.NarrowSelect;

    /// <summary>Gets the inverse cumulative frequencies of the residuals of the second stage.</summary>
    internal ReadOnlySpan<byte> ResidualProbabilityTable => Wide ? SilkCodebookTables.WideResidualProbabilityTable : SilkCodebookTables.NarrowResidualProbabilityTable;

    /// <summary>Gets the predictors of the residuals, in Q8.</summary>
    internal ReadOnlySpan<byte> Predictor => Wide ? SilkCodebookTables.WidePredictor : SilkCodebookTables.NarrowPredictor;

    /// <summary>Gets the least distance between neighbouring frequencies, in Q15.</summary>
    internal ReadOnlySpan<short> MinimumDistance => Wide ? SilkCodebookTables.WideMinimumDistance : SilkCodebookTables.NarrowMinimumDistance;
}
