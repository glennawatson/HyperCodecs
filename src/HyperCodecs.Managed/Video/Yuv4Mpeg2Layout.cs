// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video;

/// <summary>The YUV4MPEG2 header tags and exact plane lengths.</summary>
/// <param name="ChromaTag">The ASCII value of the chroma tag.</param>
/// <param name="InterlaceTag">The ASCII value of the interlacing tag.</param>
/// <param name="LumaLength">The luma plane length in bytes.</param>
/// <param name="ChromaLength">The length of each chroma plane in bytes, or zero if absent.</param>
/// <param name="AlphaLength">The alpha plane length in bytes, or zero if absent.</param>
internal readonly record struct Yuv4Mpeg2Layout(string ChromaTag, string InterlaceTag, int LumaLength, int ChromaLength, int AlphaLength);
