// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>The quantisation indices a SILK frame carries as side information.</summary>
internal sealed class SilkIndices
{
    /// <summary>The most subframes in a frame.</summary>
    internal const int MaximumSubframes = 4;

    /// <summary>The most coefficients of a line spectral frequency vector, plus the index of its first stage.</summary>
    internal const int MaximumNormalisedLineSpectralFrequencyIndices = 17;

    /// <summary>Gets the gain index of each subframe.</summary>
    internal sbyte[] Gains { get; } = new sbyte[MaximumSubframes];

    /// <summary>Gets the long-term prediction filter index of each subframe.</summary>
    internal sbyte[] LongTermPredictionFilters { get; } = new sbyte[MaximumSubframes];

    /// <summary>Gets the line spectral frequency indices: the first stage, then the residual of each coefficient.</summary>
    internal sbyte[] NormalisedLineSpectralFrequency { get; } = new sbyte[MaximumNormalisedLineSpectralFrequencyIndices];

    /// <summary>Gets or sets the index of the first pitch lag.</summary>
    internal int LagIndex { get; set; }

    /// <summary>Gets or sets the index of the pitch contour.</summary>
    internal int ContourIndex { get; set; }

    /// <summary>Gets or sets the signal type: 0 for no voice activity, 1 for unvoiced, 2 for voiced.</summary>
    internal int SignalType { get; set; }

    /// <summary>Gets or sets the quantisation offset type, 0 or 1.</summary>
    internal int QuantisationOffsetType { get; set; }

    /// <summary>Gets or sets the interpolation factor of the line spectral frequencies, in quarters; 4 means none.</summary>
    internal int NormalisedLineSpectralFrequencyInterpolation { get; set; }

    /// <summary>Gets or sets the periodicity index of the long-term prediction.</summary>
    internal int PeriodicityIndex { get; set; }

    /// <summary>Gets or sets the scaling index of the long-term prediction.</summary>
    internal int LongTermPredictionScaleIndex { get; set; }

    /// <summary>Gets or sets the seed of the pseudo random signs of the excitation.</summary>
    internal int Seed { get; set; }
}
