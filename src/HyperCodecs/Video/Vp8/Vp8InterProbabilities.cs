// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp8;

/// <summary>The binary probabilities for selecting an interframe prediction reference.</summary>
/// <param name="Intra">The zero probability for the intra/inter flag.</param>
/// <param name="Last">The zero probability for choosing the last frame.</param>
/// <param name="Golden">The zero probability for choosing golden over alternate.</param>
internal readonly record struct Vp8InterProbabilities(int Intra, int Last, int Golden);
