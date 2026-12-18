// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>A rectangle within a full output plane.</summary>
/// <param name="Pixels">The full plane.</param>
/// <param name="Stride">The samples in a full row.</param>
/// <param name="Slice">The region to fill.</param>
internal readonly record struct Ffv1SliceDecoderPlane(byte[] Pixels, int Stride, Ffv1Slice Slice);
