// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Vorbis;

namespace HyperCodecs.Tests;

/// <summary>Checks Vorbis headers and packets that are built bit by bit, including shapes an encoder never writes.</summary>
public sealed class VorbisCraftedTests
{
    /// <summary>The samples returned once two blocks overlap.</summary>
    private const int OverlapSamples = 128;

    /// <summary>The lines of the short block of the synthetic Floor 0.</summary>
    private const int ShortHalf = 64;

    /// <summary>The lines of the long block of the synthetic Floor 0.</summary>
    private const int LongHalf = 128;

    /// <summary>The modes of the setup that a packet can name beyond.</summary>
    private const int ThreeModes = 3;

    /// <summary>The submaps of the setup that has one no channel uses.</summary>
    private const int TwoSubmaps = 2;

    /// <summary>The codebooks that the residue and its packet use.</summary>
    private const int ResidueBooks = 2;

    /// <summary>The values of a residue.</summary>
    private const int ResidueValueCount = 4;

    /// <summary>The entry of the grid codebook that is made of the second, third and fourth multiplicands.</summary>
    private const int GridEntry = 86;

    /// <summary>The bytes of the identification header kept to make it too short.</summary>
    private const int ShortIdentification = 20;

    /// <summary>The first octet of a packet that names the fourth mode, which does not exist.</summary>
    private const byte MissingModePacket = 0x06;

    /// <summary>The values a type 0 residue places: the vectors are interleaved.</summary>
    private static readonly float[] InterleavedValues = [1F, 3F, 2F, 0F];

    /// <summary>The values a type 1 residue places: the vectors follow each other.</summary>
    private static readonly float[] SequentialValues = [1F, 2F, 3F, 0F];

    /// <summary>The values of the grid vector.</summary>
    private static readonly float[] GridVector = [1F, 2F, 3F];

    /// <summary>Checks that a reset decoder starts its overlap again and repeats the first result.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Reset_StartsTheOverlapAgain()
    {
        const int Order = VorbisFloorZeroInput.LongOdd;
        using var decoder = Open(VorbisFloorZeroInput.CreateTrack(Order));
        var output = new PcmBuffer();
        decoder.Decode(VorbisFloorZeroInput.CreatePacket(Order, alternate: false), output);
        decoder.Decode(VorbisFloorZeroInput.CreatePacket(Order, alternate: true), output);
        var expected = output.Samples.ToArray();

        decoder.Reset();
        output.Clear();
        decoder.Decode(VorbisFloorZeroInput.CreatePacket(Order, alternate: false), output);
        await Assert.That(output.Count).IsEqualTo(0);
        decoder.Decode(VorbisFloorZeroInput.CreatePacket(Order, alternate: true), output);
        await Assert.That(output.Samples.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that a mode number past the last mode drops the packet.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_ModeBeyondTheLastMode_ProducesNothing()
    {
        using var decoder = Open(VorbisCraftedInput.CreateTrack(VorbisCraftedInput.Setup(modes: ThreeModes, submaps: 1)));
        var output = new PcmBuffer();
        decoder.Decode(VorbisCraftedInput.Packet([0]), output);
        decoder.Decode(VorbisCraftedInput.Packet([0]), output);
        decoder.Decode(VorbisCraftedInput.Packet([MissingModePacket]), output);
        await Assert.That(output.Count).IsEqualTo(OverlapSamples);
    }

    /// <summary>Checks that a submap that no channel uses is passed over.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_SubmapWithoutChannels_IsSkipped()
    {
        using var decoder = Open(VorbisCraftedInput.CreateTrack(VorbisCraftedInput.Setup(modes: 1, submaps: TwoSubmaps)));
        var output = new PcmBuffer();
        decoder.Decode(VorbisCraftedInput.Packet([0]), output);
        decoder.Decode(VorbisCraftedInput.Packet([0]), output);
        await Assert.That(output.Count).IsEqualTo(OverlapSamples);
    }

    /// <summary>Checks that a setup header with nothing after its marker is rejected.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Parse_SetupWithOnlyTheMarker_Throws()
    {
        byte[] marker = [0x05, .. "vorbis"u8];
        await Assert.That(() => VorbisSetup.Parse(VorbisFloorZeroInput.Identification, marker)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a mapping naming a floor or residue that does not exist is rejected.</summary>
    /// <param name="floor">The floor the submap names.</param>
    /// <param name="residue">The residue the submap names.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(1, 0)]
    [Arguments(0, 1)]
    public async Task Read_MappingNamingMissingParts_Throws(int floor, int residue) =>
        await Assert.That(() => ReadMapping(VorbisCraftedInput.MappingNaming(floor, residue), 1)).Throws<InvalidDataException>();

    /// <summary>Checks that an identification header that is too short is rejected.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Parse_ShortIdentification_Throws() =>
        await Assert.That(static () => VorbisSetup.Parse(VorbisFloorZeroInput.Identification[..ShortIdentification], VorbisFloorZeroInput.Setup)).Throws<InvalidDataException>();

    /// <summary>Checks that a setup header that ends before its last field is rejected.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Parse_TruncatedSetup_Throws() =>
        await Assert.That(static () => VorbisSetup.Parse(VorbisFloorZeroInput.Identification, VorbisCraftedInput.TruncatedSetup())).Throws<InvalidDataException>();

    /// <summary>Checks that a coupling step of channels that cannot be coupled is rejected.</summary>
    /// <param name="channels">The channels of the stream.</param>
    /// <param name="magnitude">The magnitude channel.</param>
    /// <param name="angle">The angle channel.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(2, 0, 0)]
    [Arguments(3, 3, 0)]
    [Arguments(3, 0, 3)]
    public async Task Read_MappingCouplingBadChannels_Throws(int channels, int magnitude, int angle) =>
        await Assert.That(() => ReadMapping(VorbisCraftedInput.MappingCoupling(channels, magnitude, angle), channels)).Throws<InvalidDataException>();

    /// <summary>Checks that a mapping with reserved bits set is rejected.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Read_MappingWithReservedBits_Throws() =>
        await Assert.That(static () => ReadMapping(VorbisCraftedInput.MappingWithReservedBits(), 1)).Throws<InvalidDataException>();

    /// <summary>Checks that a residue pass that names a book without vectors adds nothing.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_ResidueNamingBookWithoutVectors_AddsNothing() =>
        await Assert.That(DecodeResidue(1, book: 0).AsSpan().IndexOfAnyExcept(0F)).IsEqualTo(-1);

    /// <summary>Checks that a residue places the values of a vector by its type.</summary>
    /// <param name="type">The residue type, 0 or 1.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Decode_Residue_PlacesVectorsByType(int type) =>
        await Assert.That(DecodeResidue(type, book: 1).SequenceEqual(type == 0 ? InterleavedValues : SequentialValues)).IsTrue();

    /// <summary>Checks that a grid lookup finds a whole root that floating point arithmetic rounds below.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Read_GridLookupWithExactRoot_BuildsTheGrid()
    {
        var book = VorbisCraftedInput.GridBook();
        await Assert.That(book.HasVectors).IsTrue();
        await Assert.That(book.Vector(GridEntry).SequenceEqual(GridVector)).IsTrue();
    }

    /// <summary>Checks that a lookup on a book without dimensions is rejected instead of searching forever.</summary>
    /// <param name="type">The lookup type.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Read_LookupWithoutDimensions_Throws(int type) =>
        await Assert.That(() => VorbisCraftedInput.BookWithoutDimensions(type)).Throws<InvalidDataException>();

    /// <summary>Checks that a packet that ends after the amplitude marks the floor unused.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_FloorEndingAfterAmplitude_IsAbsent() =>
        await Assert.That(DecodeFloor(VorbisCraftedInput.AngleBook(1), VorbisCraftedInput.AmplitudeOnly(), LongHalf)).IsEqualTo(VorbisFloorPresence.Absent);

    /// <summary>Checks that a codeword the angle book does not have makes the floor invalid.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_FloorWithUnknownCodeword_IsInvalid() =>
        await Assert.That(DecodeFloor(VorbisCraftedInput.IncompleteBook(), VorbisCraftedInput.AngleCodeword(1), LongHalf)).IsEqualTo(VorbisFloorPresence.Invalid);

    /// <summary>Checks that an angle of zero, which makes the response singular, makes the floor invalid.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_FloorWithSingularResponse_IsInvalid() =>
        await Assert.That(DecodeFloor(VorbisCraftedInput.AngleBook(0), VorbisCraftedInput.AngleCodeword(0), LongHalf)).IsEqualTo(VorbisFloorPresence.Invalid);

    /// <summary>Checks that a usable angle gives a curve for either block size.</summary>
    /// <param name="half">The lines of the block being decoded.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(ShortHalf)]
    [Arguments(LongHalf)]
    public async Task Decode_FloorWithUsableAngle_IsPresent(int half) =>
        await Assert.That(DecodeFloor(VorbisCraftedInput.AngleBook(1), VorbisCraftedInput.AngleCodeword(0), half)).IsEqualTo(VorbisFloorPresence.Present);

    /// <summary>Checks that a floor whose block sizes match shares its bands.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Read_FloorWithOneBlockSize_SharesItsBands()
    {
        var floor = ReadFloor(VorbisCraftedInput.AngleBook(1), ShortHalf, ShortHalf);
        await Assert.That(floor.ShortBands.Equals(floor.LongBands)).IsTrue();
    }

    /// <summary>Checks that a line whose end is not to the right of its start draws nothing.</summary>
    /// <param name="end">The right position.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(3)]
    [Arguments(5)]
    public async Task DrawLine_WithoutWidth_LeavesTheCurve(int end)
    {
        const int Marker = 7;
        const int Start = 5;
        var curve = new int[LongHalf];
        curve.AsSpan().Fill(Marker);
        VorbisFloorMath.DrawLine(Start, 1, end, 1, curve);
        await Assert.That(curve.AsSpan().IndexOfAnyExcept(Marker)).IsEqualTo(-1);
    }

    /// <summary>Opens a decoder for a track.</summary>
    /// <param name="track">The Vorbis track.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidDataException">The decoder did not open.</exception>
    private static AudioDecoder Open(MediaTrack track) =>
        AudioDecoders.Create(track) ?? throw new InvalidDataException("The synthetic Vorbis track did not open.");

    /// <summary>Reads a mapping for one channel with one floor and one residue.</summary>
    /// <param name="bytes">The mapping bits.</param>
    /// <param name="channels">The channels of the stream.</param>
    /// <returns>The mapping.</returns>
    private static VorbisMapping ReadMapping(byte[] bytes, int channels)
    {
        var reader = new LeastSignificantBitReader(bytes);
        return VorbisMapping.Read(ref reader, channels, 1, 1);
    }

    /// <summary>Decodes a one value class and two vectors into a residue of four values.</summary>
    /// <param name="type">The residue type.</param>
    /// <param name="book">The book of the residue pass.</param>
    /// <returns>The four values.</returns>
    private static float[] DecodeResidue(int type, int book)
    {
        VorbisCodebook[] books = [VorbisCraftedInput.ClassBook(), VorbisCraftedInput.VectorBook()];
        var setupReader = new LeastSignificantBitReader(VorbisCraftedInput.ResidueHeader(book));
        var residue = VorbisResidue.Read(ref setupReader, type, ResidueBooks);
        var packet = new LeastSignificantBitReader(VorbisCraftedInput.ResidueCodewords());
        var values = new float[ResidueValueCount];
        residue.Decode(ref packet, books, [values], [false], values.Length, new int[values.Length]);
        return values;
    }

    /// <summary>Reads a one angle Floor 0 that uses one book.</summary>
    /// <param name="book">The angle book.</param>
    /// <param name="shortHalf">The lines of the short block.</param>
    /// <param name="longHalf">The lines of the long block.</param>
    /// <returns>The floor.</returns>
    private static VorbisLineSpectralPairFloor ReadFloor(VorbisCodebook book, int shortHalf, int longHalf)
    {
        VorbisCodebook[] books = [book];
        var reader = new LeastSignificantBitReader(VorbisCraftedInput.FloorHeader());
        return VorbisLineSpectralPairFloors.Read(ref reader, books, shortHalf, longHalf);
    }

    /// <summary>Reads a Floor 0 and decodes one packet with it.</summary>
    /// <param name="book">The angle book.</param>
    /// <param name="packet">The packet bytes.</param>
    /// <param name="half">The lines of the block being decoded.</param>
    /// <returns>Whether the floor is used, silent or invalid.</returns>
    private static VorbisFloorPresence DecodeFloor(VorbisCodebook book, byte[] packet, int half)
    {
        VorbisCodebook[] books = [book];
        var floor = ReadFloor(book, ShortHalf, LongHalf);
        var reader = new LeastSignificantBitReader(packet);
        return VorbisLineSpectralPairFloors.Decode(ref reader, floor, books, half, new float[LongHalf]);
    }
}
