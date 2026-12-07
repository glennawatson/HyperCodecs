// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Psd;

/// <summary>The encoding of the stored composite planes.</summary>
internal enum PsdCompression
{
    /// <summary>Uncompressed samples.</summary>
    Raw = 0,

    /// <summary>Byte-oriented PackBits with one length per scanline.</summary>
    PackBits = 1,

    /// <summary>A zlib stream of unfiltered samples.</summary>
    Zip = 2,

    /// <summary>A zlib stream of predicted scanlines.</summary>
    ZipPrediction = 3,
}
