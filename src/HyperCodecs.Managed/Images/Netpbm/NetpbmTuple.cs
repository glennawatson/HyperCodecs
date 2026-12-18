// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Netpbm;

/// <summary>Identifies the visual meaning of stored samples.</summary>
internal enum NetpbmTuple
{
    /// <summary>No tuple type is declared.</summary>
    Unspecified = 0,

    /// <summary>The tuple type has no supported visual interpretation.</summary>
    Unknown = 1,

    /// <summary>One brightness sample.</summary>
    Gray = 2,

    /// <summary>A brightness sample followed by opacity.</summary>
    GrayAlpha = 3,

    /// <summary>Red, green and blue samples.</summary>
    RedGreenBlue = 4,

    /// <summary>Red, green, blue and opacity samples.</summary>
    RedGreenBlueAlpha = 5,

    /// <summary>A brightness sample with a maximum of one.</summary>
    BlackAndWhite = 6,

    /// <summary>A brightness sample and opacity, both with a maximum of one.</summary>
    BlackAndWhiteAlpha = 7,
}
