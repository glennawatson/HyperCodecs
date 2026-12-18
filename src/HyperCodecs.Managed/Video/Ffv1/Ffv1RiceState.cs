// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>A scalar Golomb-Rice context, as described in RFC 9043 §3.8.2.4.</summary>
/// <param name="Error">The accumulated absolute coded error.</param>
/// <param name="Drift">The accumulated signed error after bias adjustments.</param>
/// <param name="Bias">The context's current prediction bias.</param>
/// <param name="Count">The number of samples contributing to the estimate.</param>
internal readonly record struct Ffv1RiceState(int Error, int Drift, int Bias, int Count)
{
    /// <summary>The initial accumulated error in §3.8.2.5.</summary>
    private const int InitialError = 4;

    /// <summary>Gets the initial values for a new or reset Rice context.</summary>
    internal static Ffv1RiceState Initial => new(InitialError, 0, 0, 1);
}
