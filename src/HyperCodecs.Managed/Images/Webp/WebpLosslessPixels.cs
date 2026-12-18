// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Reconstructs VP8L pixels from literals, backward references and the color cache.</summary>
internal static class WebpLosslessPixels
{
    /// <summary>The number of byte-valued literal symbols in a tree.</summary>
    internal const int LiteralCount = 256;

    /// <summary>The first symbol for a color cache reference, after the length symbols.</summary>
    internal const int CacheStart = LiteralCount + 24;

    /// <summary>The exponent base used when hashing packed pixels into the color cache.</summary>
    private const int PixelBits = 32;

    /// <summary>The color cache hash multiplier prescribed by RFC 9649.</summary>
    private const uint CacheMultiplier = 0x1E35A7BDU;

    /// <summary>Checks cancellation after decoding at least this many additional pixels.</summary>
    private const int CancellationInterval = 1024;

    /// <summary>Decodes the entropy image in scan-line order.</summary>
    /// <param name="bits">The input bitstream.</param>
    /// <param name="trees">The prefix tree storage.</param>
    /// <param name="groups">The trees selected by the prefix group map.</param>
    /// <param name="map">The prefix group map.</param>
    /// <param name="buffer">The output image and optional color cache.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void Read(
        scoped ref WebpBits bits,
        scoped ref WebpPrefixTrees trees,
        scoped ReadOnlySpan<WebpPrefixGroup> groups,
        WebpPrefixMap map,
        scoped WebpPixelBuffer buffer,
        CancellationToken cancellationToken)
    {
        var pixels = buffer.Pixels;
        var cache = buffer.Cache;
        var position = 0;
        var cancelAt = 0;
        while (position < pixels.Length)
        {
            if (position >= cancelAt)
            {
                cancellationToken.ThrowIfCancellationRequested();
                cancelAt = position + CancellationInterval;
            }

            var group = groups[map.GroupAt(position, buffer.Width)];
            var symbol = trees.Read(ref bits, group.Green);
            var written = ReadSymbol(ref bits, ref trees, group, symbol, buffer, position);
            if (!cache.IsEmpty)
            {
                UpdateCache(cache, buffer.CacheBits, pixels.Slice(position, written));
            }

            position += written;
        }
    }

    /// <summary>Writes a literal, match, or cached color.</summary>
    /// <param name="bits">The input bitstream.</param>
    /// <param name="trees">The prefix tree storage.</param>
    /// <param name="group">The active trees.</param>
    /// <param name="symbol">The symbol read from the green tree.</param>
    /// <param name="buffer">The output image and optional color cache.</param>
    /// <param name="position">The first position to write.</param>
    /// <returns>The number of written pixels.</returns>
    private static int ReadSymbol(
        scoped ref WebpBits bits,
        scoped ref WebpPrefixTrees trees,
        WebpPrefixGroup group,
        int symbol,
        scoped WebpPixelBuffer buffer,
        int position)
    {
        if (symbol < LiteralCount)
        {
            var red = trees.Read(ref bits, group.Red);
            var blue = trees.Read(ref bits, group.Blue);
            var alpha = trees.Read(ref bits, group.Alpha);
            buffer.Pixels[position] = WebpAlphaRedGreenBlue.Pack(alpha, red, symbol, blue);
            return 1;
        }

        if (symbol >= CacheStart)
        {
            buffer.Pixels[position] = buffer.Cache[symbol - CacheStart];
            return 1;
        }

        var length = WebpDistance.ReadValue(ref bits, symbol - LiteralCount);
        var prefix = trees.Read(ref bits, group.Distance);
        var distance = WebpDistance.ToOffset(WebpDistance.ReadValue(ref bits, prefix), buffer.Width);
        Copy(buffer.Pixels, position, length, distance);
        return length;
    }

    /// <summary>Expands a backward reference as defined by RFC 9649 section 3.6.2.2.</summary>
    /// <param name="pixels">The decompressed image.</param>
    /// <param name="position">The pixel where the copy starts.</param>
    /// <param name="length">The number of pixels to copy.</param>
    /// <param name="distance">The distance to the source pixel.</param>
    /// <exception cref="InvalidDataException">The copy extends outside the pixel buffer.</exception>
    private static void Copy(Span<uint> pixels, int position, int length, int distance)
    {
        if (distance <= 0 || distance > position || length > pixels.Length - position)
        {
            throw new InvalidDataException("WebP match exceeds the decoded image.");
        }

        var output = pixels.Slice(position, length);
        var period = pixels.Slice(position - distance, Math.Min(distance, length));
        if (period.Length == 1)
        {
            output.Fill(period[0]);
            return;
        }

        period.CopyTo(output);
        for (var filled = period.Length; filled < output.Length;)
        {
            var next = Math.Min(filled, output.Length - filled);
            output[..next].CopyTo(output[filled..]);
            filled += next;
        }
    }

    /// <summary>Inserts decoded pixels into the color cache in stream order.</summary>
    /// <param name="cache">The active color cache.</param>
    /// <param name="cacheBits">The base-two logarithm of the cache size.</param>
    /// <param name="pixels">The pixels to insert.</param>
    private static void UpdateCache(Span<uint> cache, int cacheBits, ReadOnlySpan<uint> pixels)
    {
        foreach (var pixel in pixels)
        {
            var index = (CacheMultiplier * pixel) >> (PixelBits - cacheBits);
            cache[(int)index] = pixel;
        }
    }
}
