// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;
using HyperCodecs.Vorbis;

namespace HyperCodecs.Tests;

/// <summary>Writes Vorbis codebooks and setup headers bit by bit, so tests can reach shapes an encoder never produces.</summary>
internal static class VorbisCraftedInput
{
    /// <summary>The synchronisation pattern that starts every codebook.</summary>
    private const int Synchronisation = 0x564342;

    /// <summary>The packed float 1.0: mantissa 1 with the exponent that cancels the bias.</summary>
    private const int PackedOne = (788 << 21) | 1;

    /// <summary>The bits of the synchronisation pattern.</summary>
    private const int SynchronisationBits = 24;

    /// <summary>The bits of the dimension count.</summary>
    private const int DimensionBits = 16;

    /// <summary>The bits of the entry count.</summary>
    private const int EntryBits = 24;

    /// <summary>The bits of a codeword length.</summary>
    private const int LengthBits = 5;

    /// <summary>The bits of the lookup type.</summary>
    private const int LookupTypeBits = 4;

    /// <summary>The bits of a packed float.</summary>
    private const int PackedBits = 32;

    /// <summary>The bits of the multiplicand width.</summary>
    private const int ValueBitCountBits = 4;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits of a type number.</summary>
    private const int TypeBits = 16;

    /// <summary>The bits of a count that is stored less one.</summary>
    private const int CountBits = 6;

    /// <summary>The bits of a floor partition count.</summary>
    private const int PartitionBits = 5;

    /// <summary>The bits of a floor multiplier.</summary>
    private const int MultiplierBits = 2;

    /// <summary>The bits of a floor range width.</summary>
    private const int RangeBitCountBits = 4;

    /// <summary>The bits of a residue position or partition size.</summary>
    private const int PositionBits = 24;

    /// <summary>The bits of the low cascade.</summary>
    private const int CascadeBits = 3;

    /// <summary>The bits of the submap count of a mapping.</summary>
    private const int SubmapBits = 4;

    /// <summary>The reserved bits of a mapping.</summary>
    private const int ReservedBits = 2;

    /// <summary>The bits of a channel's submap.</summary>
    private const int ChannelSubmapBits = 4;

    /// <summary>The bits of a Floor 0 sample rate or Bark map size.</summary>
    private const int WordBits = 16;

    /// <summary>The bits of the amplitude width of a Floor 0.</summary>
    private const int AmplitudeWidthBits = 6;

    /// <summary>The bits of the number of angle books of a Floor 0, less one.</summary>
    private const int AngleBookCountBits = 4;

    /// <summary>The bytes cut from the end of a setup, which hold its mode.</summary>
    private const int CutBytes = 3;

    /// <summary>The sample rate of the synthetic stream.</summary>
    private const int SampleRate = 22_050;

    /// <summary>The Bark map size of the synthetic Floor 0.</summary>
    private const int BarkSize = 64;

    /// <summary>The amplitude offset of the synthetic Floor 0.</summary>
    private const int AmplitudeOffset = 100;

    /// <summary>The bits of the amplitude of the synthetic Floor 0.</summary>
    private const int AmplitudeBits = 8;

    /// <summary>The entries of the grid codebook: the cube of five, whose cube root floating point arithmetic rounds below five.</summary>
    private const int GridEntries = 125;

    /// <summary>The codeword length that holds the grid entries.</summary>
    private const int GridLength = 7;

    /// <summary>The bits of a multiplicand of the grid codebook.</summary>
    private const int GridValueBits = 3;

    /// <summary>The bits of a multiplicand of the list codebook.</summary>
    private const int ListValueBits = 2;

    /// <summary>The dimensions of the grid codebook.</summary>
    private const int GridDimensions = 3;

    /// <summary>The dimensions of the list codebook.</summary>
    private const int ListDimensions = 2;

    /// <summary>The lookup type that builds vectors from a grid.</summary>
    private const int GridLookup = 1;

    /// <summary>The lookup type that lists every vector.</summary>
    private const int ListLookup = 2;

    /// <summary>The partition size, less one, of the synthetic residue.</summary>
    private const int ResiduePartitionSize = 3;

    /// <summary>The end of the synthetic residue.</summary>
    private const int ResidueEnd = 4;

    /// <summary>The cascade of the synthetic residue: the first pass only.</summary>
    private const int ResidueCascade = 1;

    /// <summary>The first multiplicands of a grid.</summary>
    private static readonly int[] GridMultiplicands = [0, 1, 2, 3, 4];

    /// <summary>The multiplicands that list two vectors of two values.</summary>
    private static readonly int[] ListMultiplicands = [1, 2, 3, 0];

    /// <summary>One codeword of one bit.</summary>
    private static readonly int[] OneBit = [1];

    /// <summary>Two codewords of one bit.</summary>
    private static readonly int[] TwoBits = [1, 1];

    /// <summary>One codeword of two bits, which leaves half of the code space unused.</summary>
    private static readonly int[] TwoBitCode = [2];

    /// <summary>A list of one multiplicand of zero.</summary>
    private static readonly int[] ZeroValue = [0];

    /// <summary>A list of one multiplicand of one.</summary>
    private static readonly int[] OneValue = [1];

    /// <summary>Gets the word that follows the packet type in a header marker.</summary>
    private static ReadOnlySpan<byte> Word => "vorbis"u8;

    /// <summary>Reads a book of one entry and no vectors, as a residue uses to code classes.</summary>
    /// <returns>The codebook.</returns>
    internal static VorbisCodebook ClassBook() => ReadBook(1, OneBit, 0, 0, []);

    /// <summary>Reads a book of two entries that stand for the vectors (1, 2) and (3, 0).</summary>
    /// <returns>The codebook.</returns>
    internal static VorbisCodebook VectorBook() => ReadBook(ListDimensions, TwoBits, ListLookup, ListValueBits, ListMultiplicands);

    /// <summary>Reads a book of 125 entries whose vectors come from a grid of five values.</summary>
    /// <returns>The codebook.</returns>
    internal static VorbisCodebook GridBook() => ReadBook(GridDimensions, [.. Enumerable.Repeat(GridLength, GridEntries)], GridLookup, GridValueBits, GridMultiplicands);

    /// <summary>Reads a one entry book whose vector is one angle.</summary>
    /// <param name="angle">The angle, 0 or 1 radian.</param>
    /// <returns>The codebook.</returns>
    internal static VorbisCodebook AngleBook(int angle) => ReadBook(1, OneBit, ListLookup, 1, angle == 0 ? ZeroValue : OneValue);

    /// <summary>Reads a book that has one codeword of two bits, so most bit patterns are not codes.</summary>
    /// <returns>The codebook.</returns>
    internal static VorbisCodebook IncompleteBook() => ReadBook(1, TwoBitCode, ListLookup, 1, ZeroValue);

    /// <summary>Reads a book without dimensions that claims a lookup.</summary>
    /// <param name="type">The lookup type.</param>
    /// <returns>The codebook, if it is accepted.</returns>
    internal static VorbisCodebook BookWithoutDimensions(int type) => ReadBook(0, OneBit, type, 1, []);

    /// <summary>Writes the setup of a residue that covers four values with one pass of a book.</summary>
    /// <param name="book">The book of the pass: 1 is the vector book, 0 the book without vectors.</param>
    /// <returns>The bits.</returns>
    internal static byte[] ResidueHeader(int book) => new LeastSignificantBitWriter()
        .Bits(0, PositionBits).Bits(ResidueEnd, PositionBits).Bits(ResiduePartitionSize, PositionBits).Bits(0, CountBits).Bits(0, ByteBits)
        .Bits(ResidueCascade, CascadeBits).Bits(0, 1).Bits(book, ByteBits).ToArray();

    /// <summary>Writes the packet for that residue: the class of the partition, then the first and second vector.</summary>
    /// <returns>The bits.</returns>
    internal static byte[] ResidueCodewords() => new LeastSignificantBitWriter().Bits(0, 1).Bits(0, 1).Bits(1, 1).ToArray();

    /// <summary>Writes a mapping of one submap that names a floor and a residue.</summary>
    /// <param name="floor">The floor.</param>
    /// <param name="residue">The residue.</param>
    /// <returns>The bits.</returns>
    internal static byte[] MappingNaming(int floor, int residue) =>
        new LeastSignificantBitWriter().Bits(0, 1).Bits(0, 1).Bits(0, ReservedBits).Bits(0, ByteBits).Bits(floor, ByteBits).Bits(residue, ByteBits).ToArray();

    /// <summary>Writes a mapping with one coupling step.</summary>
    /// <param name="channels">The channels of the stream, which sets the width of the channel numbers.</param>
    /// <param name="magnitude">The magnitude channel.</param>
    /// <param name="angle">The angle channel.</param>
    /// <returns>The bits.</returns>
    internal static byte[] MappingCoupling(int channels, int magnitude, int angle)
    {
        var width = VorbisCodebook.IntegerLogarithm(channels - 1);
        return new LeastSignificantBitWriter().Bits(0, 1).Bits(1, 1).Bits(0, ByteBits).Bits(magnitude, width).Bits(angle, width).ToArray();
    }

    /// <summary>Builds the setup of a mono stream with its last bytes cut off.</summary>
    /// <returns>The packet.</returns>
    internal static byte[] TruncatedSetup() => Setup(1, 1)[..^CutBytes];

    /// <summary>Writes a mapping whose reserved bits are set.</summary>
    /// <returns>The bits.</returns>
    internal static byte[] MappingWithReservedBits() => new LeastSignificantBitWriter().Bits(0, 1).Bits(0, 1).Bits(1, ReservedBits).ToArray();

    /// <summary>Writes the setup of a Floor 0 of one angle that uses the first book.</summary>
    /// <returns>The bits.</returns>
    internal static byte[] FloorHeader() => new LeastSignificantBitWriter()
        .Bits(1, ByteBits).Bits(SampleRate, WordBits).Bits(BarkSize, WordBits).Bits(AmplitudeBits, AmplitudeWidthBits).Bits(AmplitudeOffset, ByteBits)
        .Bits(0, AngleBookCountBits).Bits(0, ByteBits).ToArray();

    /// <summary>Writes a Floor 0 packet that ends after its amplitude.</summary>
    /// <returns>The bits.</returns>
    internal static byte[] AmplitudeOnly() => new LeastSignificantBitWriter().Bits(1, AmplitudeBits).ToArray();

    /// <summary>Writes a Floor 0 packet of the largest amplitude, the first book and one bit of angle codeword.</summary>
    /// <param name="codeword">The bit of the codeword.</param>
    /// <returns>The bits.</returns>
    internal static byte[] AngleCodeword(int codeword) => new LeastSignificantBitWriter().Bits(byte.MaxValue, AmplitudeBits).Bits(0, 1).Bits(codeword, 1).ToArray();

    /// <summary>Builds a setup header for a mono stream with one book, one empty floor and residue, and one mapping.</summary>
    /// <param name="modes">The number of modes, all short blocks using the mapping.</param>
    /// <param name="submaps">The submaps of the mapping; the one channel is always in the first.</param>
    /// <returns>The setup packet.</returns>
    internal static byte[] Setup(int modes, int submaps)
    {
        var writer = new LeastSignificantBitWriter().Bits(0, ByteBits);
        WriteBook(writer, 1, OneBit);
        WriteLookup(writer, 0, 0, []);
        _ = writer.Bits(0, CountBits).Bits(0, TypeBits);

        // One floor of type 1 with no partitions, then one residue of type 1 that covers nothing.
        _ = writer.Bits(0, CountBits).Bits(1, TypeBits).Bits(0, PartitionBits).Bits(0, MultiplierBits).Bits(0, RangeBitCountBits);
        _ = writer.Bits(0, CountBits).Bits(1, TypeBits).Bits(0, PositionBits).Bits(0, PositionBits).Bits(0, PositionBits).Bits(0, CountBits).Bits(0, ByteBits).Bits(0, CascadeBits).Bits(0, 1);
        WriteMapping(writer, submaps);
        _ = writer.Bits(modes - 1, CountBits);
        for (var mode = 0; mode < modes; mode++)
        {
            _ = writer.Bits(0, 1).Bits(0, TypeBits).Bits(0, TypeBits).Bits(0, ByteBits);
        }

        _ = writer.Bits(1, 1);
        byte[] header = [0x05, .. Word];
        return [.. header, .. writer.ToArray()];
    }

    /// <summary>Creates the track configuration for the identification header of the Floor 0 tests and a crafted setup.</summary>
    /// <param name="setup">The setup packet.</param>
    /// <returns>The mono Vorbis track.</returns>
    internal static MediaTrack CreateTrack(byte[] setup)
    {
        var first = VorbisFloorZeroInput.Identification;
        var configuration = new byte[sizeof(int) + first.Length + sizeof(int) + setup.Length];
        BinaryPrimitives.WriteInt32LittleEndian(configuration, first.Length);
        first.CopyTo(configuration.AsSpan(sizeof(int)));
        var rest = configuration.AsSpan(sizeof(int) + first.Length);
        BinaryPrimitives.WriteInt32LittleEndian(rest, setup.Length);
        setup.CopyTo(rest[sizeof(int)..]);
        return new(0, MediaTrackKind.Audio, MediaCodec.Vorbis, SampleRate, 1, 0, 0, 0, configuration);
    }

    /// <summary>Wraps bytes as an audio packet.</summary>
    /// <param name="data">The packet bytes.</param>
    /// <returns>The packet.</returns>
    internal static MediaPacket Packet(byte[] data)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        return packet;
    }

    /// <summary>Writes the start of a codebook: the marker, the sizes and one codeword length for every entry.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="dimensions">The values in a vector.</param>
    /// <param name="lengths">The codeword length of each entry.</param>
    private static void WriteBook(LeastSignificantBitWriter writer, int dimensions, int[] lengths)
    {
        _ = writer.Bits(Synchronisation, SynchronisationBits).Bits(dimensions, DimensionBits).Bits(lengths.Length, EntryBits).Bits(0, 1).Bits(0, 1);
        foreach (var length in lengths)
        {
            _ = writer.Bits(length - 1, LengthBits);
        }
    }

    /// <summary>Writes the lookup that ends a codebook, using a minimum of zero and a step of one.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The lookup type: 0 for none, 1 for a grid, 2 for a list.</param>
    /// <param name="valueBits">The bits of each multiplicand.</param>
    /// <param name="multiplicands">The multiplicands.</param>
    private static void WriteLookup(LeastSignificantBitWriter writer, int type, int valueBits, int[] multiplicands)
    {
        _ = writer.Bits(type, LookupTypeBits);
        if (type == 0)
        {
            return;
        }

        _ = writer.Bits(0, PackedBits).Bits(PackedOne, PackedBits).Bits(valueBits - 1, ValueBitCountBits).Bits(0, 1);
        foreach (var multiplicand in multiplicands)
        {
            _ = writer.Bits(multiplicand, valueBits);
        }
    }

    /// <summary>Reads a codebook that was written bit by bit.</summary>
    /// <param name="dimensions">The values in a vector.</param>
    /// <param name="lengths">The codeword length of each entry.</param>
    /// <param name="type">The lookup type.</param>
    /// <param name="valueBits">The bits of each multiplicand.</param>
    /// <param name="multiplicands">The multiplicands.</param>
    /// <returns>The codebook.</returns>
    private static VorbisCodebook ReadBook(int dimensions, int[] lengths, int type, int valueBits, int[] multiplicands)
    {
        var writer = new LeastSignificantBitWriter();
        WriteBook(writer, dimensions, lengths);
        WriteLookup(writer, type, valueBits, multiplicands);
        var reader = new LeastSignificantBitReader(writer.ToArray());
        return VorbisCodebook.Read(ref reader);
    }

    /// <summary>Writes a mapping of type 0 for one channel, with one floor and one residue that every submap names.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="submaps">The number of submaps.</param>
    private static void WriteMapping(LeastSignificantBitWriter writer, int submaps)
    {
        _ = writer.Bits(0, CountBits).Bits(0, TypeBits);
        if (submaps > 1)
        {
            _ = writer.Bits(1, 1).Bits(submaps - 1, SubmapBits);
        }
        else
        {
            _ = writer.Bits(0, 1);
        }

        _ = writer.Bits(0, 1).Bits(0, ReservedBits);
        if (submaps > 1)
        {
            _ = writer.Bits(0, ChannelSubmapBits);
        }

        for (var submap = 0; submap < submaps; submap++)
        {
            _ = writer.Bits(0, ByteBits).Bits(0, ByteBits).Bits(0, ByteBits);
        }
    }
}
