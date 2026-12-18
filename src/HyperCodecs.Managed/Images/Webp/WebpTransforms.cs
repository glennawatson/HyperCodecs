// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Webp;

/// <summary>Reads and reverses the transform sequence in a VP8L image.</summary>
internal static class WebpTransforms
{
    /// <summary>The number of distinct transforms that can appear in the stream.</summary>
    private const int TransformCount = 4;

    /// <summary>The number of bits identifying a transform.</summary>
    private const int TransformKindBits = 2;

    /// <summary>The minimum logarithm of a transform block's edge length.</summary>
    private const int MinimumBlockBits = 2;

    /// <summary>The number of bits extending the minimum block exponent.</summary>
    private const int BlockSizeBits = 3;

    /// <summary>The number of bits storing a color table size minus one.</summary>
    private const int TableCountBits = 8;

    /// <summary>The color table limit for eight bundled pixels.</summary>
    private const int TwoColors = 2;

    /// <summary>The color table limit for four bundled pixels.</summary>
    private const int FourColors = 4;

    /// <summary>The color table limit for two bundled pixels.</summary>
    private const int SixteenColors = 16;

    /// <summary>The exponent for eight pixels in a byte.</summary>
    private const int EightPixelShift = 3;

    /// <summary>The exponent for four pixels in a byte.</summary>
    private const int FourPixelShift = 2;

    /// <summary>Reads an RFC 9649 image to a packed numerical ARGB buffer.</summary>
    /// <param name="bits">The image bitstream after its five-byte header.</param>
    /// <param name="size">The original dimensions.</param>
    /// <param name="pixels">The caller's pixel buffer.</param>
    /// <param name="cancellationToken">Cancels decoding and inversion.</param>
    internal static void Decode(scoped ref WebpBits bits, ImageSize size, scoped Span<uint> pixels, CancellationToken cancellationToken)
    {
        var storage = ArrayPool<WebpTransform>.Shared.Rent(TransformCount);
        var transforms = storage.AsSpan(0, TransformCount);
        transforms.Clear();
        try
        {
            var width = Read(ref bits, size, transforms, out var count, cancellationToken);
            var codedSize = new ImageSize(width, size.Height);
            WebpEntropy.Decode(ref bits, codedSize, allowMap: true, pixels[..(width * size.Height)], cancellationToken);
            for (var index = count - 1; index >= 0; index--)
            {
                Undo(pixels, size.Height, in transforms[index], cancellationToken);
            }
        }
        finally
        {
            foreach (var transform in transforms)
            {
                if (transform.Data is { } data)
                {
                    ArrayPool<uint>.Shared.Return(data);
                }
            }

            ArrayPool<WebpTransform>.Shared.Return(storage, clearArray: true);
        }
    }

    /// <summary>Reads each transform description and obtains the coded width.</summary>
    /// <param name="bits">The bitstream.</param>
    /// <param name="size">The original dimensions.</param>
    /// <param name="transforms">The storage for transforms in wire order.</param>
    /// <param name="count">The number of transforms that were read.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The width after applying all transforms.</returns>
    /// <exception cref="InvalidDataException">A transform occurs more than once.</exception>
    private static int Read(
        scoped ref WebpBits bits,
        ImageSize size,
        scoped Span<WebpTransform> transforms,
        out int count,
        CancellationToken cancellationToken)
    {
        count = 0;
        var width = size.Width;
        var seen = 0;
        while (bits.Read(1) != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var kind = (WebpTransformKind)bits.Read(TransformKindBits);
            var mask = 1 << (int)kind;
            if ((seen & mask) != 0)
            {
                throw new InvalidDataException("Repeated WebP lossless transform.");
            }

            seen |= mask;
            var transform = ReadOne(ref bits, kind, new(width, size.Height), cancellationToken);
            transforms[count] = transform;
            count++;
            if (kind == WebpTransformKind.Index)
            {
                width = WebpEntropy.Blocks(width, transform.Bits);
            }
        }

        return width;
    }

    /// <summary>Reads the auxiliary data for one transform.</summary>
    /// <param name="bits">The input bitstream.</param>
    /// <param name="kind">The transform kind.</param>
    /// <param name="size">The dimensions before this transform.</param>
    /// <param name="cancellationToken">Cancels decoding auxiliary data.</param>
    /// <returns>The transform and its table, if any.</returns>
    private static WebpTransform ReadOne(scoped ref WebpBits bits, WebpTransformKind kind, ImageSize size, CancellationToken cancellationToken)
    {
        if (kind == WebpTransformKind.SubtractGreen)
        {
            return new(kind, size.Width, 0, null, 0);
        }

        if (kind == WebpTransformKind.Index)
        {
            var count = bits.Read(TableCountBits) + 1;
            var palette = ReadTable(ref bits, new(count, 1), cancellationToken);
            for (var index = 1; index < count; index++)
            {
                palette[index] = WebpAlphaRedGreenBlue.Add(palette[index], palette[index - 1]);
            }

            return new(kind, size.Width, BundleShift(count), palette, count);
        }

        var shift = MinimumBlockBits + bits.Read(BlockSizeBits);
        var tableSize = new ImageSize(WebpEntropy.Blocks(size.Width, shift), WebpEntropy.Blocks(size.Height, shift));
        var table = ReadTable(ref bits, tableSize, cancellationToken);
        return new(kind, size.Width, shift, table, tableSize.Width * tableSize.Height);
    }

    /// <summary>Decodes a transform table from an auxiliary entropy image.</summary>
    /// <param name="bits">The compressed input.</param>
    /// <param name="size">The table dimensions.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The rented table.</returns>
    private static uint[] ReadTable(scoped ref WebpBits bits, ImageSize size, CancellationToken cancellationToken)
    {
        var count = size.Width * size.Height;
        var table = ArrayPool<uint>.Shared.Rent(count);
        try
        {
            WebpEntropy.Decode(ref bits, size, allowMap: false, table.AsSpan(0, count), cancellationToken);
            return table;
        }
        catch
        {
            ArrayPool<uint>.Shared.Return(table);
            throw;
        }
    }

    /// <summary>Chooses the number of times to halve the width for a color table.</summary>
    /// <param name="count">The table's entry count.</param>
    /// <returns>The packing exponent.</returns>
    private static int BundleShift(int count) =>
        count switch
        {
            <= TwoColors => EightPixelShift,
            <= FourColors => FourPixelShift,
            <= SixteenColors => 1,
            _ => 0,
        };

    /// <summary>Inverts one transform in place.</summary>
    /// <param name="pixels">The working ARGB pixels.</param>
    /// <param name="height">The image height.</param>
    /// <param name="transform">The transform to revert.</param>
    /// <param name="cancellationToken">Cancels transform processing.</param>
    private static void Undo(Span<uint> pixels, int height, in WebpTransform transform, CancellationToken cancellationToken)
    {
        var size = new ImageSize(transform.Width, height);
        var table = transform.Data.AsSpan(0, transform.Count);
        switch (transform.Kind)
        {
            case WebpTransformKind.Predictor:
            {
                WebpPredictor.Undo(pixels, size, table, transform.Bits, cancellationToken);
                break;
            }

            case WebpTransformKind.Color:
            {
                WebpColorTransform.Undo(pixels, size, table, transform.Bits, cancellationToken);
                break;
            }

            case WebpTransformKind.SubtractGreen:
            {
                for (var y = 0; y < height; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    WebpAlphaRedGreenBlue.AddGreen(pixels.Slice(y * size.Width, size.Width));
                }

                break;
            }

            default:
            {
                WebpColorIndex.Undo(pixels, size, table, transform.Bits, cancellationToken);
                break;
            }
        }
    }
}
