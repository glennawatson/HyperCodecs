// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>A picture plane with separate visible dimensions and coded row stride.</summary>
/// <param name="Samples">The packed coded samples.</param>
/// <param name="Stride">The coded width in samples.</param>
/// <param name="Width">The visible width in samples.</param>
/// <param name="Height">The visible height in samples.</param>
internal readonly record struct H263WarpPlane(byte[] Samples, int Stride, int Width, int Height);
