// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The signalled profile and input limits of a progressive MPEG sequence.</summary>
/// <param name="Code">The H.262 profile and level byte, or zero for MPEG-1.</param>
/// <param name="BitRate">The upper VBV input rate in bits per second.</param>
/// <param name="BufferUnits">The VBV buffer size in units of 16,384 bits.</param>
internal readonly record struct MpegVideoEncodeProfile(byte Code, int BitRate, int BufferUnits);
