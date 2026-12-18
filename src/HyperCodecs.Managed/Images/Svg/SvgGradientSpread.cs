// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>Controls gradient sampling outside its specified interval.</summary>
internal enum SvgGradientSpread
{
    /// <summary>Extends the end stop on each side.</summary>
    Pad = 0,

    /// <summary>Repeats the same stop order.</summary>
    Repeat = 1,

    /// <summary>Reverses the stop order on alternating intervals.</summary>
    Reflect = 2,
}
