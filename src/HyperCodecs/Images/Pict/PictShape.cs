// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Pict;

/// <summary>The drawing verbs shared by QuickDraw shape families.</summary>
internal enum PictShape
{
    /// <summary>Paints the border using the current pen.</summary>
    Frame = 0,

    /// <summary>Paints the interior using the current pen pattern.</summary>
    Paint = 1,

    /// <summary>Fills the interior using the current background pattern.</summary>
    Erase = 2,

    /// <summary>Inverts the current colors within the shape.</summary>
    Invert = 3,

    /// <summary>Applies the current fill pattern within the shape.</summary>
    Fill = 4,
}
