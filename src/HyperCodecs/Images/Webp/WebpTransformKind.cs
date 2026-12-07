// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>A transform allowed in a VP8L image.</summary>
internal enum WebpTransformKind
{
    /// <summary>Pixel prediction using resolved neighbors.</summary>
    Predictor = 0,

    /// <summary>Block-wise color decorrelation.</summary>
    Color = 1,

    /// <summary>Color decorrelation by subtracting the green channel.</summary>
    SubtractGreen = 2,

    /// <summary>Pixel bundling and a table of color indices.</summary>
    Index = 3,
}
