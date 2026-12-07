// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>How H.263 Annex P fills samples outside the reference picture.</summary>
public enum H263WarpFill
{
    /// <summary>Repeats the nearest border sample.</summary>
    Clip = 0,

    /// <summary>Fills all components with 128.</summary>
    Gray = 1,

    /// <summary>Fills luma with 16 and chroma with 128.</summary>
    Black = 2,

    /// <summary>Fills each component with the specified sample value.</summary>
    Color = 3,
}
