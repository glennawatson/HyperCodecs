// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A header box that may be present with an empty payload.</summary>
/// <param name="payload">The bytes inside the box.</param>
internal readonly ref struct Jpeg2000FileBoxesBox(ReadOnlySpan<byte> payload)
{
    /// <summary>Gets the bytes inside the box.</summary>
    internal ReadOnlySpan<byte> Payload { get; } = payload;

    /// <summary>Gets whether a box was found.</summary>
    internal bool Present { get; } = true;
}
