// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>The two possible backing stores of a range-coded plane and its target rectangle.</summary>
/// <param name="Bytes">The byte backing store, empty for high precision.</param>
/// <param name="Wide">The high-precision backing store, empty for bytes.</param>
/// <param name="Stride">The samples in a full row.</param>
/// <param name="Slice">The region to fill.</param>
internal readonly record struct Ffv1SliceDecoderRangePlane(byte[] Bytes, ushort[] Wide, int Stride, Ffv1Slice Slice);
