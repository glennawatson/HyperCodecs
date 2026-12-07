// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>A nonzero coefficient in the H.263 zigzag scan.</summary>
/// <param name="Run">The number of preceding zero coefficients.</param>
/// <param name="Level">The signed quantized value.</param>
/// <param name="IsLast">Whether this is the final nonzero coefficient.</param>
internal readonly record struct H263CoefficientEvent(int Run, int Level, bool IsLast)
{
    /// <summary>Gets whether this event was written using an escape code.</summary>
    internal bool WasEscaped { get; init; }
}
