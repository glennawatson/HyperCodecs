// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The quantisation matrices of a video object layer, in raster order.</summary>
/// <param name="Intra">The matrix for intra blocks.</param>
/// <param name="Inter">The matrix for inter blocks.</param>
internal readonly record struct Mpeg4Matrices(byte[] Intra, byte[] Inter);
