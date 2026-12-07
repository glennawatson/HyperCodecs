// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Netpbm;

/// <summary>Identifies how the samples are stored.</summary>
internal enum NetpbmRasterKind
{
    /// <summary>Grayscale or RGB decimal samples.</summary>
    PlainSamples = 0,

    /// <summary>ASCII zero or one per pixel, without required pixel separators.</summary>
    PlainBitmap = 1,

    /// <summary>Eight monochrome pixels per byte, most significant bit first.</summary>
    PackedBitmap = 2,

    /// <summary>One or two bytes per unsigned sample, most significant byte first.</summary>
    RawSamples = 3,
}
