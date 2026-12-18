// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Audio;

namespace HyperCodecs.Containers;

/// <summary>The validated WAVE layout with its computed frame and format lengths.</summary>
/// <param name="Format">The input format.</param>
/// <param name="Coding">The wire format values.</param>
/// <param name="FrameBytes">The bytes in a frame.</param>
/// <param name="FormatLength">The format payload size.</param>
internal readonly record struct WaveFileHeaderLayout(WaveEncodingFormat Format, WaveFileHeaderSampleCoding Coding, int FrameBytes, int FormatLength);
