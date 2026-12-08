// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Pict;

/// <summary>The row layout stored by a bitmap operation code.</summary>
internal enum PictPacking
{
    /// <summary>Uncompressed pixels with the original stride.</summary>
    Raw = 0,

    /// <summary>Uncompressed RGB triplets without padding bytes.</summary>
    RedGreenBlue = 1,

    /// <summary>PackBits where each sample is a byte.</summary>
    Bytes = 2,

    /// <summary>PackBits where each sample is an RGB555 word.</summary>
    Words = 3,

    /// <summary>Byte PackBits producing one plane per component.</summary>
    Planes = 4,
}
