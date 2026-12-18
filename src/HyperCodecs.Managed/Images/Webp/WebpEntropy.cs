// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Webp;

/// <summary>Decodes a VP8L spatial image or a nested entropy-coded auxiliary image.</summary>
internal static class WebpEntropy
{
    /// <summary>The largest color cache exponent allowed by RFC 9649.</summary>
    private const int MaximumCacheBits = 11;

    /// <summary>The number of bits used to store the color cache exponent.</summary>
    private const int CacheSizeBits = 4;

    /// <summary>The largest stack-backed color cache.</summary>
    private const int StackCacheSize = 64;

    /// <summary>The number of distance prefix codes.</summary>
    private const int DistanceAlphabet = 40;

    /// <summary>The initial capacity of the prefix tree arena.</summary>
    private const int TreeStorage = 128;

    /// <summary>The minimum logarithm of the prefix map block size.</summary>
    private const int MinimumBlockBits = 2;

    /// <summary>The number of bits that extend the minimum prefix map block size.</summary>
    private const int BlockSizeBits = 3;

    /// <summary>Decodes the pixel stream into a contiguous array of numerical ARGB values.</summary>
    /// <param name="bits">The compressed input.</param>
    /// <param name="size">The coded image size.</param>
    /// <param name="allowMap">Whether the spatial image can have a separate entropy map.</param>
    /// <param name="output">The exact number of pixels to write.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void Decode(
        scoped ref WebpBits bits,
        ImageSize size,
        bool allowMap,
        scoped Span<uint> output,
        CancellationToken cancellationToken)
    {
        var cacheBits = ReadCacheBits(ref bits);
        var map = allowMap && bits.Read(1) != 0 ? ReadMap(ref bits, size, cancellationToken) : new WebpPrefixMap(null, 0, 0, 1);
        try
        {
            DecodeGroups(ref bits, size.Width, map, cacheBits, output, cancellationToken);
        }
        finally
        {
            if (map.Pixels is { } pixels)
            {
                ArrayPool<uint>.Shared.Return(pixels);
            }
        }
    }

    /// <summary>Rounds an entropy image dimension up to a count of subsampled blocks.</summary>
    /// <param name="length">The full dimension.</param>
    /// <param name="shift">The block size exponent.</param>
    /// <returns>The number of blocks.</returns>
    internal static int Blocks(int length, int shift) => ((length - 1) >> shift) + 1;

    /// <summary>Reads a validated optional cache exponent.</summary>
    /// <param name="bits">The compressed input.</param>
    /// <returns>Zero when absent, otherwise the base-two logarithm of the cache size.</returns>
    /// <exception cref="InvalidDataException">The cache exponent is outside the permitted range.</exception>
    private static int ReadCacheBits(scoped ref WebpBits bits)
    {
        if (bits.Read(1) == 0)
        {
            return 0;
        }

        var exponent = bits.Read(CacheSizeBits);
        return exponent is >= 1 and <= MaximumCacheBits
            ? exponent
            : throw new InvalidDataException("Invalid WebP color cache size.");
    }

    /// <summary>Reads the auxiliary image holding the prefix group assignments.</summary>
    /// <param name="bits">The compressed input.</param>
    /// <param name="size">The coded image size.</param>
    /// <param name="cancellationToken">Cancels map decoding.</param>
    /// <returns>The prefix map holding a rented pixel buffer.</returns>
    private static WebpPrefixMap ReadMap(scoped ref WebpBits bits, ImageSize size, CancellationToken cancellationToken)
    {
        var shift = MinimumBlockBits + bits.Read(BlockSizeBits);
        var mapSize = new ImageSize(Blocks(size.Width, shift), Blocks(size.Height, shift));
        var count = mapSize.Width * mapSize.Height;
        var storage = ArrayPool<uint>.Shared.Rent(count);
        try
        {
            var pixels = storage.AsSpan(0, count);
            Decode(ref bits, mapSize, allowMap: false, pixels, cancellationToken);
            var groupCount = CountGroups(pixels, mapSize.Width, cancellationToken);
            return new(storage, mapSize.Width, shift, groupCount);
        }
        catch
        {
            ArrayPool<uint>.Shared.Return(storage);
            throw;
        }
    }

    /// <summary>Counts the groups up to the largest index in a decoded entropy map.</summary>
    /// <param name="pixels">The prefix map pixels.</param>
    /// <param name="width">The prefix map width.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>The number of groups stored in the bitstream.</returns>
    private static int CountGroups(ReadOnlySpan<uint> pixels, int width, CancellationToken cancellationToken)
    {
        var maximum = 0;
        for (var position = 0; position < pixels.Length; position += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var pixel in pixels.Slice(position, width))
            {
                maximum = Math.Max(maximum, WebpPrefixMap.GroupOf(pixel));
            }
        }

        return maximum + 1;
    }

    /// <summary>Reads the prefix groups and reconstructs the entropy-coded pixels.</summary>
    /// <param name="bits">The compressed input.</param>
    /// <param name="width">The coded image width.</param>
    /// <param name="map">The prefix groups assigned to the image.</param>
    /// <param name="cacheBits">The color cache exponent, or zero when absent.</param>
    /// <param name="output">The packed ARGB output.</param>
    /// <param name="cancellationToken">Cancels image decoding.</param>
    private static void DecodeGroups(
        scoped ref WebpBits bits,
        int width,
        WebpPrefixMap map,
        int cacheBits,
        scoped Span<uint> output,
        CancellationToken cancellationToken)
    {
        var cacheSize = cacheBits == 0 ? 0 : 1 << cacheBits;
        var trees = new WebpPrefixTrees(TreeStorage);
        var rented = map.GroupCount == 1 ? null : ArrayPool<WebpPrefixGroup>.Shared.Rent(map.GroupCount);
        uint[]? cacheStorage = null;
        Span<WebpPrefixGroup> groups = rented is null ? stackalloc WebpPrefixGroup[1] : rented.AsSpan(0, map.GroupCount);
        try
        {
            Span<uint> cache = cacheSize <= StackCacheSize
                ? stackalloc uint[cacheSize]
                : (cacheStorage = ArrayPool<uint>.Shared.Rent(cacheSize)).AsSpan(0, cacheSize);
            cache.Clear();
            ReadGroups(ref bits, ref trees, groups, cacheSize, cancellationToken);
            var buffer = new WebpPixelBuffer(output, width, cache, cacheBits);
            WebpLosslessPixels.Read(ref bits, ref trees, groups, map, buffer, cancellationToken);
        }
        finally
        {
            trees.Dispose();
            if (cacheStorage is not null)
            {
                ArrayPool<uint>.Shared.Return(cacheStorage);
            }

            if (rented is not null)
            {
                ArrayPool<WebpPrefixGroup>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Reads each group's trees in wire order.</summary>
    /// <param name="bits">The compressed input.</param>
    /// <param name="trees">The arena for the new trees.</param>
    /// <param name="groups">The destination group indices.</param>
    /// <param name="cacheSize">The number of cache symbols.</param>
    /// <param name="cancellationToken">Cancels prefix tree decoding.</param>
    private static void ReadGroups(
        scoped ref WebpBits bits,
        scoped ref WebpPrefixTrees trees,
        scoped Span<WebpPrefixGroup> groups,
        int cacheSize,
        CancellationToken cancellationToken)
    {
        foreach (ref var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            group = new(
                WebpCodeLengths.Read(ref bits, ref trees, WebpLosslessPixels.CacheStart + cacheSize),
                WebpCodeLengths.Read(ref bits, ref trees, WebpLosslessPixels.LiteralCount),
                WebpCodeLengths.Read(ref bits, ref trees, WebpLosslessPixels.LiteralCount),
                WebpCodeLengths.Read(ref bits, ref trees, WebpLosslessPixels.LiteralCount),
                WebpCodeLengths.Read(ref bits, ref trees, DistanceAlphabet));
        }
    }
}
