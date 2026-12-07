// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Selects the picture header and motion vector rules for H.263.</summary>
public enum H263MotionMode
{
    /// <summary>Uses baseline vectors that point inside the reference picture.</summary>
    Bounded = 0,

    /// <summary>Uses the wider Annex D vector range and repeats the nearest reference sample outside the picture.</summary>
    Unrestricted = 1,

    /// <summary>Writes extended picture headers with bounded motion.</summary>
    ExtendedBounded = 2,

    /// <summary>Writes extended picture headers with the size-dependent Annex D vector range.</summary>
    ExtendedLimited = 3,

    /// <summary>Writes extended picture headers with Annex D vectors limited only by the reference boundary.</summary>
    ExtendedUnlimited = 4,
}
