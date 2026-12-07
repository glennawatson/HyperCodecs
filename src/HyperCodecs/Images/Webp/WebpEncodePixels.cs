// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Webp;

/// <summary>Identifies constant rasters and computes the VP8L left-predictor residuals.</summary>
internal static class WebpEncodePixels
{
    /// <summary>The green byte shift in an RGBA word.</summary>
    internal const int GreenShift = 8;

    /// <summary>The blue byte shift in an RGBA word.</summary>
    internal const int BlueShift = 16;

    /// <summary>The alpha byte shift in an RGBA word.</summary>
    internal const int AlphaShift = 24;

    /// <summary>The number of pixels checked between cancellation points in a linear scan.</summary>
    private const int ScanBlock = 4_096;

    /// <summary>The first-pixel predictor and the alpha mask of a little-endian RGBA word.</summary>
    private const uint OpaqueBlack = 0xFF000000U;

    /// <summary>The alpha mask when reading a big-endian word without normalizing bytes.</summary>
    private const uint BigEndianAlphaMask = 0x000000FFU;

    /// <summary>The two low bytes of separate 16-bit lanes.</summary>
    private const uint AlternateBytes = 0x00FF00FFU;

    /// <summary>One additional bit in each lane isolates per-byte borrows.</summary>
    private const uint GuardBits = 0x01000100U;

    /// <summary>Checks equality and alpha in a single scan, stopping when both answers are known.</summary>
    /// <param name="source">The complete nonempty RGBA raster.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The constant-pixel and alpha information.</returns>
    internal static WebpEncodePixelInfo Analyze(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var words = MemoryMarshal.Cast<byte, uint>(source);
        var first = words[0];
        var alphaMask = BitConverter.IsLittleEndian ? OpaqueBlack : BigEndianAlphaMask;
        var different = 0U;
        var opacity = alphaMask;
        for (var start = 0; start < words.Length; start += ScanBlock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AnalyzeBlock(words.Slice(start, Math.Min(ScanBlock, words.Length - start)), first, ref different, ref opacity);
            if (different != 0 && opacity != alphaMask)
            {
                break;
            }
        }

        return new(BitConverter.IsLittleEndian ? first : BinaryPrimitives.ReverseEndianness(first), different == 0, opacity != alphaMask);
    }

    /// <summary>Copies literal words, or computes the per-byte residual using RFC 9649 §3.5.1.</summary>
    /// <param name="source">The original packed bytes.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">Scratch for the encoded RGBA words.</param>
    /// <param name="predict">Whether to write left-predicted residuals.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Prepare(ReadOnlySpan<byte> source, ImageSize size, Span<uint> destination, bool predict, CancellationToken cancellationToken)
    {
        if (!predict)
        {
            CopyLiteralWords(source, destination);
            return;
        }

        var rowBytes = size.Width * ImageSize.PixelBytes;
        var firstAbove = OpaqueBlack;
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = source.Slice(y * rowBytes, rowBytes);
            var first = BinaryPrimitives.ReadUInt32LittleEndian(row);
            var output = destination.Slice(y * size.Width, size.Width);
            output[0] = Difference(first, firstAbove);
            PredictRow(row, output);
            firstAbove = first;
        }
    }

    /// <summary>Accumulates pixel differences and opacity for one bounded scan block.</summary>
    /// <param name="words">The pixel words in native byte order.</param>
    /// <param name="first">The first pixel in the same byte order.</param>
    /// <param name="different">The union of all changed bits.</param>
    /// <param name="opacity">The intersection of opaque-alpha bits.</param>
    private static void AnalyzeBlock(ReadOnlySpan<uint> words, uint first, ref uint different, ref uint opacity)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var target = Vector128.Create(first);
            var differences = Vector128<uint>.Zero;
            var opaque = Vector128.Create(uint.MaxValue);
            for (; index <= words.Length - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                var block = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(words[index..]));
                differences |= block ^ target;
                opaque &= block;
            }

            MergeLanes(differences, opaque, ref different, ref opacity);
        }

        for (; index < words.Length; index++)
        {
            different |= words[index] ^ first;
            opacity &= words[index];
        }
    }

    /// <summary>Reduces the vector opacity and difference indicators into their scalar counterparts.</summary>
    /// <param name="differences">The union of changed bits in each lane.</param>
    /// <param name="opaque">The opacity intersection in each lane.</param>
    /// <param name="different">The scalar change accumulator.</param>
    /// <param name="opacity">The scalar opacity accumulator.</param>
    private static void MergeLanes(Vector128<uint> differences, Vector128<uint> opaque, ref uint different, ref uint opacity)
    {
        for (var lane = 0; lane < Vector128<uint>.Count; lane++)
        {
            different |= differences.GetElement(lane);
            opacity &= opaque.GetElement(lane);
        }
    }

    /// <summary>Reads the little-endian representation of each untransformed pixel.</summary>
    /// <param name="source">The RGBA bytes.</param>
    /// <param name="destination">The encoded words.</param>
    private static void CopyLiteralWords(ReadOnlySpan<byte> source, Span<uint> destination)
    {
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.Cast<byte, uint>(source).CopyTo(destination);
            return;
        }

        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = BinaryPrimitives.ReadUInt32LittleEndian(source[(index * ImageSize.PixelBytes)..]);
        }
    }

    /// <summary>Predicts all pixels after the first one from their original left neighbors.</summary>
    /// <param name="row">The original RGBA row.</param>
    /// <param name="output">The encoded row, with its first residual filled.</param>
    private static void PredictRow(ReadOnlySpan<byte> row, Span<uint> output)
    {
        var position = ImageSize.PixelBytes;
        if (BitConverter.IsLittleEndian && Vector128.IsHardwareAccelerated)
        {
            var bytes = MemoryMarshal.AsBytes(output);
            for (; position <= row.Length - Vector128<byte>.Count; position += Vector128<byte>.Count)
            {
                var current = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(row[position..]));
                var left = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(row[(position - ImageSize.PixelBytes)..]));
                (current - left).StoreUnsafe(ref bytes[position]);
            }
        }

        for (; position < row.Length; position += ImageSize.PixelBytes)
        {
            var current = BinaryPrimitives.ReadUInt32LittleEndian(row[position..]);
            var left = BinaryPrimitives.ReadUInt32LittleEndian(row[(position - ImageSize.PixelBytes)..]);
            output[position / ImageSize.PixelBytes] = Difference(current, left);
        }
    }

    /// <summary>Subtracts corresponding bytes in separate modulo-256 lanes.</summary>
    /// <param name="current">The original RGBA word.</param>
    /// <param name="previous">The predicted RGBA word.</param>
    /// <returns>The four byte residuals.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Difference(uint current, uint previous)
    {
        var even = (((current & AlternateBytes) | GuardBits) - (previous & AlternateBytes)) & AlternateBytes;
        var odd = ((((current >> GreenShift) & AlternateBytes) | GuardBits) - ((previous >> GreenShift) & AlternateBytes)) & AlternateBytes;
        return even | (odd << GreenShift);
    }
}
