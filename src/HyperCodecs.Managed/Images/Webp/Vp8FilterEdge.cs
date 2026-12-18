// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The flattened sample indices of a horizontal or vertical VP8 edge.</summary>
/// <param name="Start">The first sample immediately below or to the right of the edge.</param>
/// <param name="Length">The number of segments straddling the edge.</param>
/// <param name="Along">The sample step along the edge.</param>
/// <param name="Across">The sample step across the edge.</param>
internal readonly record struct Vp8FilterEdge(int Start, int Length, int Along, int Across);
