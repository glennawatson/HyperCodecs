// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>How big a predicted block is and the distance between the rows it is written to.</summary>
/// <param name="Width">The block width.</param>
/// <param name="Height">The block height.</param>
/// <param name="Stride">The distance between destination rows.</param>
internal readonly record struct Mpeg4BlockShape(int Width, int Height, int Stride);
