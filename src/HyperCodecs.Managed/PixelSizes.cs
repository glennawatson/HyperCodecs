// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>The sizes of pixels and samples the codecs work in, which never change.</summary>
internal static class PixelSizes
{
    /// <summary>The number of bytes per RGBA pixel.</summary>
    internal const int RgbaBytes = 4;

    /// <summary>The number of bits in a byte sample plane.</summary>
    internal const int ByteSampleBits = 8;
}
