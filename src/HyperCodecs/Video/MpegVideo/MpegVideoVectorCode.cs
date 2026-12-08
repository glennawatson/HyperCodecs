// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Motion-vector syntax for one prediction direction.</summary>
/// <param name="Horizontal">The horizontal range code.</param>
/// <param name="Vertical">The vertical range code.</param>
/// <param name="FullPixel">Whether MPEG-1 stores the vectors at full-sample precision.</param>
internal readonly record struct MpegVideoVectorCode(int Horizontal, int Vertical, bool FullPixel);
