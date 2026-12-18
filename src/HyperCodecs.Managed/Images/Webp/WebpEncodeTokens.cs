// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Webp;

/// <summary>Emits literals and bounded left or above references in VP8L scan order.</summary>
internal ref struct WebpEncodeTokens
{
    /// <summary>The greatest allowed reference length in RFC 9649 §3.6.2.2.</summary>
    private const int MaximumMatch = 4_096;

    /// <summary>The shortest reference that avoids two more pixel literals.</summary>
    private const int MinimumMatch = 3;

    /// <summary>The distance prefix for the sample immediately above the current pixel.</summary>
    private const int Above = 0;

    /// <summary>The distance prefix for the preceding pixel in scan order.</summary>
    private const int Previous = 1;

    /// <summary>The number of length prefixes that require no extra bits.</summary>
    private const int DirectLengths = 4;

    /// <summary>The bias in the length prefix when extra bits are present.</summary>
    private const int PrefixBias = 2;

    /// <summary>The literal or transformed image words.</summary>
    private readonly ReadOnlySpan<uint> _pixels;

    /// <summary>The distance in pixels to the preceding row.</summary>
    private readonly int _width;

    /// <summary>Initializes a new instance of the <see cref="WebpEncodeTokens"/> struct.</summary>
    /// <param name="pixels">The image words in scan order.</param>
    /// <param name="width">The width of the encoded image in pixels.</param>
    internal WebpEncodeTokens(ReadOnlySpan<uint> pixels, int width)
    {
        _pixels = pixels;
        _width = width;
    }

    /// <summary>Gets the scan index of the next pixel.</summary>
    internal int Position { get; private set; }

    /// <summary>Gets the next literal or reference and advances by its represented pixel count.</summary>
    /// <param name="token">The data needed to encode the next image symbol.</param>
    /// <returns>Whether any pixels remained.</returns>
    internal bool MoveNext(out WebpEncodeToken token)
    {
        if (Position == _pixels.Length)
        {
            token = default;
            return false;
        }

        var available = Math.Min(MaximumMatch, _pixels.Length - Position);
        var left = Match(1, available);
        var above = left == available ? 0 : Match(_width, available);
        var length = Math.Max(left, above);
        token = length < MinimumMatch
            ? new(_pixels[Position], 1, 0, 0, 0, 0)
            : Reference(length, above > left ? Above : Previous);
        Position += token.Length;
        return true;
    }

    /// <summary>Converts a reference length to its prefix and extra bits.</summary>
    /// <param name="length">The number of matching pixels.</param>
    /// <param name="distance">One of the two spatial distance prefixes.</param>
    /// <returns>The reference token.</returns>
    private static WebpEncodeToken Reference(int length, int distance)
    {
        if (length <= DirectLengths)
        {
            return new(0, length, length - 1, distance, 0, 0);
        }

        var zeroBased = (uint)(length - 1);
        var extraBits = BitOperations.Log2(zeroBased) - 1;
        var prefix = (extraBits << 1) + PrefixBias + (int)((zeroBased >> extraBits) & 1);
        return new(0, length, prefix, distance, zeroBased & ((1U << extraBits) - 1), extraBits);
    }

    /// <summary>Compares complete pixel words, vectorizing over longer compatible runs.</summary>
    /// <param name="current">The current scan suffix.</param>
    /// <param name="reference">The preceding scan suffix of the same length.</param>
    /// <returns>The number of equal starting pixels.</returns>
    private static int MatchPrefix(ReadOnlySpan<uint> current, ReadOnlySpan<uint> reference)
    {
        var length = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; length <= current.Length - Vector128<uint>.Count; length += Vector128<uint>.Count)
            {
                var next = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(current[length..]));
                var previous = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(reference[length..]));
                if (!Vector128.EqualsAll(next, previous))
                {
                    break;
                }
            }
        }

        for (; length < current.Length; length++)
        {
            if (current[length] != reference[length])
            {
                break;
            }
        }

        return length;
    }

    /// <summary>Finds the matching prefix without looking outside the encoded raster.</summary>
    /// <param name="distance">The number of pixels to look back.</param>
    /// <param name="available">The number of pixels remaining under the match limit.</param>
    /// <returns>The match length, or zero when no reference is possible.</returns>
    private readonly int Match(int distance, int available) => Position < distance || available < MinimumMatch || _pixels[Position] != _pixels[Position - distance]
        ? 0
        : MatchPrefix(_pixels.Slice(Position, available), _pixels.Slice(Position - distance, available));
}
