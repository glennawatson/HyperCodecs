// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Eps;

/// <summary>A section of an EPS file, whose range has been validated against the input.</summary>
/// <param name="Offset">The first byte of the section.</param>
/// <param name="Length">The section's byte count, or zero if absent.</param>
internal readonly record struct EpsRange(int Offset, int Length)
{
    /// <summary>Gets the exclusive end of the section.</summary>
    internal int End => Offset + Length;
}
