// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Bmp;

/// <summary>The encoding of a Windows bitmap pixel array.</summary>
internal enum BmpCompression : uint
{
    /// <summary>Uncompressed indexed or BGR pixels.</summary>
    RedGreenBlue = 0,

    /// <summary>Run-length encoded 8-bit palette indices.</summary>
    RunLength8 = 1,

    /// <summary>Run-length encoded 4-bit palette indices.</summary>
    RunLength4 = 2,

    /// <summary>Uncompressed pixels with explicit channel masks.</summary>
    BitFields = 3,

    /// <summary>An embedded JPEG image.</summary>
    Jpeg = 4,

    /// <summary>An embedded PNG image.</summary>
    Png = 5,

    /// <summary>Uncompressed pixels with explicit RGBA channel masks.</summary>
    AlphaBitFields = 6,
}
