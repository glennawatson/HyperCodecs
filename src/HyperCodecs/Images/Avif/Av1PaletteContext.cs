// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>The preferred index and probability context for a two-colour AV1 palette symbol.</summary>
/// <param name="PreferredIndex">The index represented by symbol zero.</param>
/// <param name="ProbabilityIndex">The palette cumulative distribution row.</param>
internal readonly record struct Av1PaletteContext(int PreferredIndex, int ProbabilityIndex);
