// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>How a stroke turns a corner.</summary>
public enum ImageLineJoin
{
    /// <summary>A circle as wide as the stroke rounds the corner.</summary>
    Round = 0,

    /// <summary>A straight cut joins the two outer edges.</summary>
    Bevel = 1,
}
