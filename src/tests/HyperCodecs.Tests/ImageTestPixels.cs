// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Makes repeatable pixel data for image-operation tests.</summary>
internal static class ImageTestPixels
{
    /// <summary>The alpha channel index in a four-byte pixel.</summary>
    private const int AlphaIndex = sizeof(uint) - 1;

    /// <summary>Builds a frame with deterministic colour and alpha values.</summary>
    /// <param name="size">The frame size.</param>
    /// <param name="seed">The starting generator value.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    /// <returns>The caller-owned frame.</returns>
    internal static ImageFrame Create(ImageSize size, uint seed, CancellationToken cancellationToken) => Create(size, seed, opaque: false, cancellationToken);

    /// <summary>Builds a frame with deterministic colour and optional full opacity.</summary>
    /// <param name="size">The frame size.</param>
    /// <param name="seed">The starting generator value.</param>
    /// <param name="opaque">Whether to replace each alpha byte with full opacity.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    /// <returns>The caller-owned frame.</returns>
    internal static ImageFrame Create(ImageSize size, uint seed, bool opaque, CancellationToken cancellationToken)
    {
        var straight = new byte[size.RedGreenBlueAlphaByteCount];
        var state = seed | 1;
        for (var index = 0; index < straight.Length; index++)
        {
            state = XorShift32.Next(state);
            straight[index] = opaque && (index & AlphaIndex) == AlphaIndex ? byte.MaxValue : (byte)state;
        }

        return ImageFrame.FromStraight(straight, size, cancellationToken);
    }

    /// <summary>Finds the largest byte difference from a reference of the same length.</summary>
    /// <param name="actual">The decoded pixels.</param>
    /// <param name="expected">The reference pixels.</param>
    /// <returns>The largest absolute difference.</returns>
    internal static int MaximumDifference(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> expected)
    {
        var maximum = 0;
        for (var index = 0; index < actual.Length; index++)
        {
            maximum = Math.Max(maximum, Math.Abs(actual[index] - expected[index]));
        }

        return maximum;
    }
}
