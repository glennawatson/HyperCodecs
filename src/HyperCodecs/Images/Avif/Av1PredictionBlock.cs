// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Geometry and residual flag for the AV1 tile's prediction block.</summary>
/// <param name="Size">The square block dimension in pixels.</param>
/// <param name="Skip">True if the block does not code a residual.</param>
internal readonly record struct Av1PredictionBlock(int Size, bool Skip);
