// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Specifies how much colour detail a baseline JPEG retains.</summary>
public enum JpegChromaSubsampling
{
    /// <summary>Use one chroma sample for every pixel.</summary>
    Yuv444 = 0,

    /// <summary>Share one chroma sample between two horizontal pixels.</summary>
    Yuv422 = 1,

    /// <summary>Share one chroma sample between four pixels in a two-by-two square.</summary>
    Yuv420 = 2,
}
