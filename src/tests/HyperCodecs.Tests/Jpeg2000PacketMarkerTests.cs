// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies SOP, EPH and packet-body placement with file-level tests.</summary>
public sealed class Jpeg2000PacketMarkerTests
{
    /// <summary>The original single-block grayscale image.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>Both packet delimiting options in COD.</summary>
    private const Jpeg2000PacketMarkers Both = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader;

    /// <summary>Checks that markers delimit the header without shifting the compressed body.</summary>
    /// <param name="order">The progression code from Table A.16.</param>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after comparing all output pixels.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task Decode_MarkersAndOmittedSopDoNotChangePixels(int order, CancellationToken token)
    {
        var source = await ReadFixtureAsync(token);
        var expected = ImageDecoders.Load(Jpeg2000PrecinctInput.Build(source, defaultSizes: false, resolutionFirst: false, token).Data, token);
        var sample = Jpeg2000PacketMarkerInput.Build(source, (Jpeg2000Progression)order, Both, omitFirst: true, token);
        var actual = ImageDecoders.Load(sample.Data, token);

        await Assert.That(actual.Size).IsEqualTo(expected.Size);
        await Assert.That(actual.Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();
    }

    /// <summary>Rejects malformed SOP lengths, incorrect Nsop, and a missing EPH after an empty header.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after all marker errors are checked.</returns>
    [Test]
    public async Task Decode_RejectsInvalidPacketMarkers(CancellationToken token)
    {
        const int LastLengthByte = 3;
        const int LastSequenceByte = 5;
        var source = await ReadFixtureAsync(token);
        var sample = Jpeg2000PacketMarkerInput.Build(source, Jpeg2000Progression.PositionComponentResolutionLayer, Both, omitFirst: true, token);
        var badLength = ChangeByte(sample.Data, sample.Start + LastLengthByte);
        var badNumber = ChangeByte(sample.Data, sample.Start + LastSequenceByte);
        var badEnd = ChangeByte(sample.Data, sample.EndHeader + 1);

        await Assert.That(() => ImageDecoders.Load(badLength, token)).Throws<InvalidDataException>();
        await Assert.That(() => ImageDecoders.Load(badNumber, token)).Throws<InvalidDataException>();
        await Assert.That(() => ImageDecoders.Load(badEnd, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the single-marker modes independently and rejects an SOP not permitted by COD.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after all modes are checked.</returns>
    [Test]
    public async Task Decode_SupportsIndependentSopAndEphFlags(CancellationToken token)
    {
        var source = await ReadFixtureAsync(token);
        var startOfPacket = Jpeg2000PacketMarkerInput.Build(source, Jpeg2000Progression.ResolutionPositionComponentLayer, Jpeg2000PacketMarkers.Start, omitFirst: false, token);
        var endOfPacketHeader = Jpeg2000PacketMarkerInput.Build(source, Jpeg2000Progression.ResolutionPositionComponentLayer, Jpeg2000PacketMarkers.EndHeader, omitFirst: false, token);
        await Assert.That(ImageDecoders.Load(startOfPacket.Data, token).Pixels.Span.SequenceEqual(ImageDecoders.Load(endOfPacketHeader.Data, token).Pixels.Span)).IsTrue();

        startOfPacket.Data[startOfPacket.Coding] ^= (byte)Jpeg2000PacketMarkers.Start;
        await Assert.That(() => ImageDecoders.Load(startOfPacket.Data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a long run of empty marked headers and rejects an invalid delimiter at its end.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after verifying the empty run.</returns>
    [Test]
    public async Task Decode_ValidatesTrailingMarkersInEmptyRun(CancellationToken token)
    {
        var source = await ReadFixtureAsync(token);
        var expected = ImageDecoders.Load(Jpeg2000PrecinctInput.BuildEmpty(source, token), token);
        var marked = Jpeg2000PacketMarkerInput.BuildEmpty(source, token);
        await Assert.That(ImageDecoders.Load(marked, token).Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();

        marked[^(sizeof(ushort) + 1)] ^= 1;
        await Assert.That(() => ImageDecoders.Load(marked, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks Nsop rollover through unmarked packets.</summary>
    /// <returns>A task that completes after the wrapped SOP is read.</returns>
    [Test]
    public async Task Sequence_WrapsAfter65536Packets()
    {
        const int BytesInStartOfPacket = sizeof(uint) + sizeof(ushort);
        const byte SegmentLength = sizeof(uint);
        var sequence = new Jpeg2000PacketSequence(Jpeg2000PacketMarkers.Start);
        for (var index = 0; index < ushort.MaxValue; index++)
        {
            _ = sequence.ReadStart([0]);
        }

        var last = sequence.ReadStart([0xFF, 0x91, 0, SegmentLength, 0xFF, 0xFF]);
        var first = sequence.ReadStart([0xFF, 0x91, 0, SegmentLength, 0, 0]);
        await Assert.That(last).IsEqualTo(BytesInStartOfPacket);
        await Assert.That(first).IsEqualTo(BytesInStartOfPacket);
    }

    /// <summary>Checks that B.10.1 stuffing is consumed before the EPH delimiter.</summary>
    /// <returns>A task that completes after checking the packet-body position.</returns>
    [Test]
    public async Task Header_ConsumesStuffedByteBeforeEph()
    {
        const int ByteBits = 8;
        const int BodyOffset = 4;
        var reader = new Jpeg2000PacketHeaderBits([0xFF, 0, 0xFF, 0x92, 0x17]);
        _ = reader.ReadBits(ByteBits);
        var offset = reader.EndHeader(requiresEndOfPacketHeader: true);
        await Assert.That(offset).IsEqualTo(BodyOffset);
    }

    /// <summary>Fuzzes SOP or EPH bytes and verifies that malformed codestreams cannot write outside the image.</summary>
    /// <param name="token">Cancels reading and fuzzing.</param>
    /// <returns>A task that completes after the generated mutations.</returns>
    [Test]
    public async Task MutatedMarkers_StayWithinTheImage(CancellationToken token)
    {
        const int Trials = 100;
        const string Seed = "0N0XIzNsQ0O2";
        var source = await ReadFixtureAsync(token);
        var sample = Jpeg2000PacketMarkerInput.Build(source, Jpeg2000Progression.ComponentPositionResolutionLayer, Both, omitFirst: true, token);
        var size = ImageDecoders.GetSize(sample.Data, token);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount + 1];
        var positions = Gen.OneOf(Gen.Int[sample.Start, sample.Start + sizeof(uint) + sizeof(ushort) - 1], Gen.Int[sample.EndHeader, sample.EndHeader + 1]);
        Gen.Select(positions, Gen.Byte[1, byte.MaxValue], static (offset, mask) => new Mutation(offset, mask))
            .Sample(mutation => CheckMutation(ChangeByte(sample.Data, mutation.Offset, mutation.Mask), pixels, size, token), seed: Seed, iter: Trials, threads: 1);
    }

    /// <summary>Checks a damaged packet without letting an exception hide an output guard overwrite.</summary>
    /// <param name="source">The mutated codestream.</param>
    /// <param name="pixels">The destination with one guard byte after the image.</param>
    /// <param name="size">The dimensions expected from the unchanged SIZ.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the guard byte remains intact.</returns>
    private static bool CheckMutation(byte[] source, byte[] pixels, ImageSize size, CancellationToken token)
    {
        const byte Guard = 0x97;
        pixels[^1] = Guard;
        try
        {
            return ImageDecoders.Decode(source, pixels, token) == size && pixels[^1] == Guard;
        }
        catch (InvalidDataException)
        {
            return pixels[^1] == Guard;
        }
    }

    /// <summary>Copies a sample and inverts one bit.</summary>
    /// <param name="source">The unmodified codestream.</param>
    /// <param name="position">The byte to mutate.</param>
    /// <returns>The mutated copy.</returns>
    private static byte[] ChangeByte(byte[] source, int position) => ChangeByte(source, position, 1);

    /// <summary>Copies a sample and changes the bits selected by a generated mask.</summary>
    /// <param name="source">The unmodified codestream.</param>
    /// <param name="position">The byte to mutate.</param>
    /// <param name="mask">The bits to invert.</param>
    /// <returns>The mutated copy.</returns>
    private static byte[] ChangeByte(byte[] source, int position, byte mask)
    {
        var copy = source.AsSpan().ToArray();
        copy[position] ^= mask;
        return copy;
    }

    /// <summary>Reads the release fixture.</summary>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The codestream bytes.</returns>
    private static Task<byte[]> ReadFixtureAsync(CancellationToken token) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture), token);

    /// <summary>A generated packet marker mutation.</summary>
    /// <param name="Offset">The byte position.</param>
    /// <param name="Mask">The bits to invert.</param>
    private readonly record struct Mutation(int Offset, byte Mask);
}
