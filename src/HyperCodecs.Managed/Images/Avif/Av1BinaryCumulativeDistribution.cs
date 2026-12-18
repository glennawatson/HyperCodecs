// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>The mutable probability and sample count for a binary AV1 symbol.</summary>
internal record struct Av1BinaryCumulativeDistribution
{
    /// <summary>The number of observations, saturated at the probability update limit.</summary>
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="Av1BinaryCumulativeDistribution"/> struct.</summary>
    /// <param name="probability">The initial cumulative probability of symbol zero.</param>
    internal Av1BinaryCumulativeDistribution(int probability)
    {
        Probability = probability;
        _count = 0;
    }

    /// <summary>Gets the current cumulative probability of symbol zero.</summary>
    internal int Probability { readonly get; private set; }

    /// <summary>Adapts the probability toward the decoded bit.</summary>
    /// <param name="bit">The observed bit, zero or one.</param>
    internal void Update(int bit)
    {
        Probability = Av1CumulativeDistributionAdaptation.Toward(Probability, bit == 0 ? Av1SymbolReader.Scale : 0, Av1CumulativeDistributionAdaptation.Rate(_count, 1));
        _count = Math.Min(_count + 1, Av1CumulativeDistributionAdaptation.Limit);
    }
}
