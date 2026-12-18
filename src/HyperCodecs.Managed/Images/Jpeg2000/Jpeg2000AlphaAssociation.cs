// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The meaning of the final component of a wrapped JPEG 2000 image.</summary>
public enum Jpeg2000AlphaAssociation
{
    /// <summary>Every component is a colour plane.</summary>
    None = 0,

    /// <summary>The final component is opacity; the colours are unassociated.</summary>
    Straight = 1,

    /// <summary>The final component is opacity; the caller has multiplied all colours by it.</summary>
    Premultiplied = 2,
}
