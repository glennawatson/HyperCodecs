// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>The bounds and default distribution of one sequence alphabet.</summary>
/// <param name="symbolCount">The number of permitted symbols.</param>
/// <param name="maximumAccuracy">The maximum table size exponent.</param>
/// <param name="defaultAccuracy">The default table size exponent.</param>
/// <param name="defaultProbabilities">The normalized default probabilities.</param>
internal readonly ref struct ZstandardSequenceAlphabet(int symbolCount, int maximumAccuracy, int defaultAccuracy, ReadOnlySpan<short> defaultProbabilities)
{
    /// <summary>Gets the number of permitted symbols.</summary>
    internal int Size { get; } = symbolCount;

    /// <summary>Gets the maximum table accuracy.</summary>
    internal int AccuracyLimit { get; } = maximumAccuracy;

    /// <summary>Gets the default table accuracy.</summary>
    internal int PredefinedAccuracy { get; } = defaultAccuracy;

    /// <summary>Gets the normalized default probabilities.</summary>
    internal ReadOnlySpan<short> Predefined { get; } = defaultProbabilities;
}
