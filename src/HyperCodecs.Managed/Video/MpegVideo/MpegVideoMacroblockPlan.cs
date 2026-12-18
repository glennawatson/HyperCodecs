// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The coded transform blocks and geometry of one macroblock.</summary>
/// <param name="Address">The macroblock address in frame raster order.</param>
/// <param name="Scale">The active quantizer scale.</param>
/// <param name="Pattern">A bit for each coded transform block, starting with the high bit.</param>
/// <param name="Intra">Whether the transform supplies samples instead of residuals.</param>
/// <param name="FieldDiscreteCosineTransform">Whether the transform blocks are arranged by field.</param>
internal readonly record struct MpegVideoMacroblockPlan(int Address, int Scale, int Pattern, bool Intra, bool FieldDiscreteCosineTransform);
