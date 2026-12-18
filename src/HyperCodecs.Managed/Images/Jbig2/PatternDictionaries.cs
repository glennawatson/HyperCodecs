// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes the packed collective bitmap specified by T.88 §§6.7 and 7.4.4.</summary>
internal static class PatternDictionaries
{
    /// <summary>The byte offset of GRAYMAX after the flags and the pattern dimensions.</summary>
    private const int MaximumOffset = 3;

    /// <summary>The pattern dictionary header length.</summary>
    private const int HeaderSize = MaximumOffset + sizeof(uint);

    /// <summary>The three bits identifying a doubly modified read byte stream or an arithmetic template.</summary>
    private const byte CodingMask = 0x07;

    /// <summary>Decodes a bounded pattern dictionary segment, without splitting its collective bitmap.</summary>
    /// <param name="source">The complete segment payload.</param>
    /// <param name="token">Cancels bitmap decoding.</param>
    /// <returns>The decoded dictionary and its rental.</returns>
    /// <exception cref="InvalidDataException">The dictionary header or dimensions are invalid.</exception>
    internal static PatternDictionary Decode(ReadOnlySpan<byte> source, CancellationToken token)
    {
        if (source.Length < HeaderSize)
        {
            throw new InvalidDataException("The JBIG2 pattern dictionary header is truncated.");
        }

        var flags = source[0];
        var width = source[1];
        var height = source[MaximumOffset - 1];
        var count = (ulong)BinaryPrimitives.ReadUInt32BigEndian(source[MaximumOffset..]) + 1;
        if (width == 0 || height == 0 || (long)count * width * height > Jbig2Limits.MaximumPatternPixels || (flags & ~CodingMask) != 0)
        {
            throw new InvalidDataException("The JBIG2 pattern dictionary has invalid dimensions or flags.");
        }

        if ((flags & SegmentPayloads.ModifiedModifiedReadFlag) != 0 && (flags >> 1) != 0)
        {
            throw new InvalidDataException("A JBIG2 MMR pattern dictionary cannot use an arithmetic template.");
        }

        return DecodeBitmap(source[HeaderSize..], new(width, height), (int)count, flags, token);
    }

    /// <summary>Reconstructs a dictionary's original horizontally joined bitmap.</summary>
    /// <param name="source">The coded bitmap.</param>
    /// <param name="size">The dimensions of each pattern.</param>
    /// <param name="count">The number of pattern cells.</param>
    /// <param name="flags">The entropy coding flags.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The collective bitmap and its rental.</returns>
    private static PatternDictionary DecodeBitmap(ReadOnlySpan<byte> source, ImageSize size, int count, byte flags, CancellationToken token)
    {
        var collective = new ImageSize(size.Width * count, size.Height);
        var length = BilevelBitmap.GetLength(collective);
        var dictionary = new PatternDictionary(size, count, length / size.Height, ArrayPool<byte>.Shared.Rent(length));
        try
        {
            if ((flags & SegmentPayloads.ModifiedModifiedReadFlag) != 0)
            {
                _ = CcittFax.DecodeModifiedModifiedRead(source, dictionary.Pixels, collective, requireEndOfBlock: false, token);
            }
            else
            {
                DecodeArithmetic(source, dictionary, collective, flags >> 1, token);
            }

            return dictionary;
        }
        catch
        {
            dictionary.Release();
            throw;
        }
    }

    /// <summary>Decodes arithmetic patterns with their implicit pattern-width adaptive pixel (T.88 Table 27).</summary>
    /// <param name="source">The arithmetic data.</param>
    /// <param name="dictionary">The collective bitmap that receives the pixels.</param>
    /// <param name="size">The collective dimensions.</param>
    /// <param name="template">The selected context template.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeArithmetic(ReadOnlySpan<byte> source, in PatternDictionary dictionary, ImageSize size, int template, CancellationToken token)
    {
        Span<short> coordinates = stackalloc short[GenericTemplate.MaximumPixels * sizeof(ushort)];
        var offsets = GenericTemplate.PrepareImplicit(template, (short)-dictionary.Size.Width, 0, coordinates);
        var count = 1 << (offsets.Length / sizeof(ushort));
        var contexts = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            var states = contexts.AsSpan(0, count);
            states.Clear();
            dictionary.Pixels.Clear();
            var decoder = new ArithmeticDecoder(source);
            GenericRegions.DecodeArithmetic(ref decoder, offsets, -1, size, dictionary.Pixels, states, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(contexts);
        }
    }
}
