// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Availability of the edge samples for intra prediction within a tile.</summary>
/// <param name="Above">Whether the transform has reconstructed samples immediately above it.</param>
/// <param name="Left">Whether the transform has reconstructed samples immediately left of it.</param>
/// <param name="ExtendTop">Whether top-right samples are available instead of repeating the edge.</param>
internal readonly record struct Vp9PredictionEdges(bool Above, bool Left, bool ExtendTop);
