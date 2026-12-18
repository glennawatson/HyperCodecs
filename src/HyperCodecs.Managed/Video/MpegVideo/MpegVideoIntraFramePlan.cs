// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The MPEG headers and quantizer applied to one encoded intra picture.</summary>
/// <param name="Layout">The coded sequence layout.</param>
/// <param name="TemporalReference">The frame number modulo the header's temporal range.</param>
/// <param name="Quantizer">The slice quantizer code.</param>
internal readonly record struct MpegVideoIntraFramePlan(MpegVideoEncodeLayout Layout, int TemporalReference, int Quantizer);
