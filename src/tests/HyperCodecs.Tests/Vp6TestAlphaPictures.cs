// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Joins the colour and alpha pictures of a VP6 with alpha packet.</summary>
internal static class Vp6TestAlphaPictures
{
    /// <summary>The bytes that give the length of the colour picture.</summary>
    internal const int LengthBytes = 3;

    /// <summary>Joins a colour and an alpha picture behind the 24-bit length of the colour picture.</summary>
    /// <param name="colour">The colour picture.</param>
    /// <param name="alpha">The alpha picture.</param>
    /// <returns>The packet data.</returns>
    internal static byte[] Join(byte[] colour, byte[] alpha) =>
        [(byte)(colour.Length >> 16), (byte)(colour.Length >> 8), (byte)colour.Length, .. colour, .. alpha];
}
