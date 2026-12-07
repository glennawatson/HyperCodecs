// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>A signed reconstructed motion vector on the picture's prediction lattice.</summary>
/// <param name="X">The horizontal offset.</param>
/// <param name="Y">The vertical offset.</param>
internal readonly record struct MpegVideoVector(int X, int Y);
