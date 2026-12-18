// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Vorbis;

/// <summary>Reads Vorbis I §6.2 Floor 0 setup and packet data.</summary>
internal static class VorbisLineSpectralPairFloors
{
    /// <summary>The shared width of order, amplitude offset and codebook numbers.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of sample rate and Bark map size.</summary>
    private const int WordBits = 16;

    /// <summary>The width of the amplitude field's bit count.</summary>
    private const int AmplitudeBitCount = 6;

    /// <summary>The width of the codebook count minus one.</summary>
    private const int BookCountBits = 4;

    /// <summary>Reads the configuration and precomputes the frequency map for each block size.</summary>
    /// <param name="reader">The setup header at the first Floor 0 field.</param>
    /// <param name="books">The stream's codebooks.</param>
    /// <param name="shortHalf">The number of short block spectrum lines.</param>
    /// <param name="longHalf">The number of long block spectrum lines.</param>
    /// <returns>The complete Floor 0 configuration.</returns>
    /// <exception cref="InvalidDataException">The floor has invalid dimensions or codebook references.</exception>
    internal static VorbisLineSpectralPairFloor Read(ref LeastSignificantBitReader reader, ReadOnlySpan<VorbisCodebook> books, int shortHalf, int longHalf)
    {
        var order = (int)reader.Read(ByteBits);
        var rate = (int)reader.Read(WordBits);
        var barkSize = (int)reader.Read(WordBits);
        var amplitudeBits = (int)reader.Read(AmplitudeBitCount);
        var amplitudeOffset = (int)reader.Read(ByteBits);
        if (order == 0 || rate == 0 || barkSize == 0)
        {
            throw new InvalidDataException("A Vorbis Floor 0 configuration has zero order, rate or Bark map size.");
        }

        var indices = ReadBookIndices(ref reader, books);
        var shortBands = VorbisLineSpectralPairBands.Create(rate, barkSize, shortHalf);
        var longBands = longHalf == shortHalf ? shortBands : VorbisLineSpectralPairBands.Create(rate, barkSize, longHalf);
        return new(order, amplitudeBits, amplitudeOffset, indices, shortBands, longBands);
    }

    /// <summary>Reads the amplitude and coefficients, evaluating one linear gain per occupied Bark band.</summary>
    /// <param name="reader">The audio packet at the first bit of the encoded floor.</param>
    /// <param name="floor">The parsed floor setup.</param>
    /// <param name="books">The stream codebooks.</param>
    /// <param name="half">The number of spectrum lines in the current block.</param>
    /// <param name="gains">Caller-owned storage for the decoded linear gains.</param>
    /// <returns>Whether the channel has a usable curve, is silent, or has an invalid floor code.</returns>
    [SkipLocalsInit]
    internal static VorbisFloorPresence Decode(ref LeastSignificantBitReader reader, VorbisLineSpectralPairFloor floor, ReadOnlySpan<VorbisCodebook> books, int half, Span<float> gains)
    {
        var amplitude = reader.ReadLong(floor.AmplitudeBits);
        if (amplitude == 0 || reader.IsOverrun)
        {
            return VorbisFloorPresence.Absent;
        }

        var book = (int)reader.Read(VorbisCodebook.IntegerLogarithm(floor.BookIndices.Length));
        if (reader.IsOverrun)
        {
            return VorbisFloorPresence.Absent;
        }

        if (book >= floor.BookIndices.Length)
        {
            return VorbisFloorPresence.Invalid;
        }

        Span<double> angles = stackalloc double[byte.MaxValue];
        angles = angles[..floor.Order];
        var read = ReadAngles(ref reader, books[floor.BookIndices[book]], angles);
        if (read != VorbisFloorPresence.Present)
        {
            return read;
        }

        var bands = GetBands(floor, half);
        var peak = ((double)amplitude * floor.AmplitudeOffset) / ((1UL << floor.AmplitudeBits) - 1);
        return VorbisLineSpectralPairResponse.Evaluate(angles, bands, peak, floor.AmplitudeOffset, gains) ? VorbisFloorPresence.Present : VorbisFloorPresence.Invalid;
    }

    /// <summary>Returns the Bark frequency runs of the active block.</summary>
    /// <param name="floor">The configured Floor 0.</param>
    /// <param name="half">The number of spectrum lines in the current block.</param>
    /// <returns>The nonempty Bark bands in ascending frequency order.</returns>
    internal static ReadOnlySpan<VorbisLineSpectralPairBand> GetBands(VorbisLineSpectralPairFloor floor, int half) =>
        floor.ShortBands.Span[^1].End == half ? floor.ShortBands.Span : floor.LongBands.Span;

    /// <summary>Reads and validates the vector book references.</summary>
    /// <param name="reader">The bits of the Floor 0 setup.</param>
    /// <param name="books">The stream's codebooks.</param>
    /// <returns>The codebook index list in packet selection order.</returns>
    /// <exception cref="InvalidDataException">The setup ends early or references a book without vectors.</exception>
    private static byte[] ReadBookIndices(ref LeastSignificantBitReader reader, ReadOnlySpan<VorbisCodebook> books)
    {
        var indices = new byte[(int)reader.Read(BookCountBits) + 1];
        for (var index = 0; index < indices.Length; index++)
        {
            var book = (byte)reader.Read(ByteBits);
            if (reader.IsOverrun || book >= books.Length || !books[book].HasVectors || books[book].Dimensions == 0)
            {
                throw new InvalidDataException("A Vorbis Floor 0 configuration references an invalid vector codebook.");
            }

            indices[index] = book;
        }

        return indices;
    }

    /// <summary>Accumulates vector offsets, consuming and truncating the last vector if it exceeds the order.</summary>
    /// <param name="reader">The codeword bits in the audio packet.</param>
    /// <param name="book">The already validated vector codebook.</param>
    /// <param name="angles">The span of coefficients needed by the specified order.</param>
    /// <returns>The packet's floor status.</returns>
    private static VorbisFloorPresence ReadAngles(ref LeastSignificantBitReader reader, VorbisCodebook book, scoped Span<double> angles)
    {
        var previous = 0D;
        var offset = 0;
        while (offset < angles.Length)
        {
            var entry = book.Decode(ref reader);
            if (reader.IsOverrun)
            {
                return VorbisFloorPresence.Absent;
            }

            if (entry < 0)
            {
                return VorbisFloorPresence.Invalid;
            }

            var vector = book.Vector(entry);
            var count = Math.Min(vector.Length, angles.Length - offset);
            for (var index = 0; index < count; index++)
            {
                angles[offset + index] = previous + vector[index];
            }

            previous += vector[^1];
            offset += count;
        }

        return VorbisFloorPresence.Present;
    }
}
