// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>One FFV1 gradient-to-context mapping and its optional initial probabilities.</summary>
/// <param name="Values">The five consecutive tables of 256 signed offsets.</param>
/// <param name="ContextCount">The number of probability groups selected by the tables.</param>
/// <param name="InitialStates">Custom initial states, or null for the RFC 9043 default.</param>
internal sealed record Ffv1QuantizationSet(int[] Values, int ContextCount, byte[]? InitialStates)
{
    /// <summary>Gets the number of bytes for the set's adaptive probabilities.</summary>
    internal int StateBytes => ContextCount * Ffv1RangeStates.SymbolContexts;
}
