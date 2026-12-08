// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Checksums;
using HyperCodecs.Flac;

namespace HyperCodecs.Tests;

/// <summary>Tests the reading of FLAC frame headers and stream information, including every coded size and rate and every refusal.</summary>
public sealed class FlacHeaderTests
{
    /// <summary>The block size code that says a 16 bit size follows.</summary>
    private const int BlockSizeLong = 0x07;

    /// <summary>The block size code that says an 8 bit size follows.</summary>
    private const int BlockSizeShort = 0x06;

    /// <summary>The sample rate code that says kilohertz follow.</summary>
    private const int RateKilohertz = 0x0C;

    /// <summary>The sample rate code that says hertz follow.</summary>
    private const int RateHertz = 0x0D;

    /// <summary>The sample rate code that says tens of hertz follow.</summary>
    private const int RateTens = 0x0E;

    /// <summary>The sample rate code that is not allowed.</summary>
    private const int RateForbidden = 0x0F;

    /// <summary>The sample rate code of 44.1 kHz.</summary>
    private const int Rate44100 = 0x09;

    /// <summary>The sample size code of 16 bits.</summary>
    private const int Size16 = 0x04;

    /// <summary>The sample size code that comes from the stream information.</summary>
    private const int SizeFromStream = 0x00;

    /// <summary>The sample size code the format reserves.</summary>
    private const int SizeReserved = 0x03;

    /// <summary>The channel assignment the format reserves.</summary>
    private const int AssignmentReserved = 0x0B;

    /// <summary>The bits of the stream information of these tests.</summary>
    private const int StreamBits = 0x18;

    /// <summary>The sample rate of the stream information of these tests.</summary>
    private const int StreamRate = 0xAC44;

    /// <summary>The first sync byte.</summary>
    private const byte SyncFirst = 0xFF;

    /// <summary>The second sync byte of a fixed block size stream.</summary>
    private const byte SyncSecond = 0xF8;

    /// <summary>The codes byte of a header with a block size that follows and 44.1 kHz.</summary>
    private const byte ShortBlockAndRate = 0x69;

    /// <summary>The assignment and size byte of a mono 16 bit header.</summary>
    private const byte MonoSixteen = 0x08;

    /// <summary>The numbers whose coded length changes, which cover every length of coded number.</summary>
    private static readonly long[] Numbers =
    [
        0x00, 0x7F, 0x80, 0x7FF, 0x800, 0xFFFF, 0x10000, 0x1F_FFFF, 0x20_0000, 0x3FF_FFFF, 0x400_0000, 0x7FFF_FFFF, 0xF_FFFF_FFFF,
    ];

    /// <summary>Checks that a header with each way of coding the block size and rate is read to the size and rate it codes.</summary>
    /// <param name="kind">The way of coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ExplicitCoding.BlockSixteenBits)]
    [Arguments(ExplicitCoding.RateKilohertz)]
    [Arguments(ExplicitCoding.RateHertz)]
    [Arguments(ExplicitCoding.RateTens)]
    public async Task TryParse_ExplicitSizeOrRate_IsRead(ExplicitCoding kind)
    {
        var fields = FieldsFor(kind);
        var parsed = FlacFrameHeader.TryParse(FlacFrameBuilder.Header(fields), Information(), out var header);

        await Assert.That(parsed).IsTrue();
        await Assert.That(header.BlockSize).IsEqualTo(kind == ExplicitCoding.BlockSixteenBits ? 0x200 : 0x10);
        await Assert.That(header.SampleRate).IsEqualTo(kind switch
        {
            ExplicitCoding.RateKilohertz => 0x2C * 0x03E8,
            ExplicitCoding.RateHertz => 0xAC44,
            ExplicitCoding.RateTens => 0x1112 * 0x0A,
            _ => StreamRate,
        });
    }

    /// <summary>Checks that each block size code that names a size gives that size.</summary>
    /// <param name="code">The block size code.</param>
    /// <param name="size">The block size.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x01, 192)]
    [Arguments(0x02, 576)]
    [Arguments(0x03, 1152)]
    [Arguments(0x04, 2304)]
    [Arguments(0x05, 4608)]
    [Arguments(0x08, 256)]
    [Arguments(0x09, 512)]
    [Arguments(0x0A, 1024)]
    [Arguments(0x0B, 2048)]
    [Arguments(0x0C, 4096)]
    [Arguments(0x0D, 8192)]
    [Arguments(0x0E, 16_384)]
    [Arguments(0x0F, 32_768)]
    public async Task TryParse_BlockSizeCode_GivesTheSize(int code, int size)
    {
        var fields = new FlacHeaderFields(code, Rate44100, 0, Size16, 0);
        var parsed = FlacFrameHeader.TryParse(FlacFrameBuilder.Header(fields), Information(), out var header);

        await Assert.That(parsed).IsTrue();
        await Assert.That(header.BlockSize).IsEqualTo(size);
    }

    /// <summary>Checks that numbers of every coded length are read back, and that a variable block header counts samples.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryParse_NumbersOfEveryLength_AreReadBack()
    {
        foreach (var number in Numbers)
        {
            var fields = new FlacHeaderFields(BlockSizeShort, Rate44100, 0, Size16, number) { BlockExtra = [0x0F], Variable = true };
            var parsed = FlacFrameHeader.TryParse(FlacFrameBuilder.Header(fields), Information(), out var header);

            await Assert.That(parsed).IsTrue();
            await Assert.That(header.Number).IsEqualTo(number);
            await Assert.That(header.FirstSample(0x10)).IsEqualTo(number);
        }

        var fixedBlock = new FlacHeaderFields(BlockSizeShort, Rate44100, 0, SizeFromStream, 0x03) { BlockExtra = [0x0F] };
        var fixedParsed = FlacFrameHeader.TryParse(FlacFrameBuilder.Header(fixedBlock), Information(), out var fixedHeader);

        await Assert.That(fixedParsed).IsTrue();
        await Assert.That(fixedHeader.FirstSample(0x10)).IsEqualTo(0x30);
        await Assert.That(fixedHeader.BitsPerSample).IsEqualTo(StreamBits);
    }

    /// <summary>Checks that a header cut at every length, or with one of its fields wrong, is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryParse_CutOrWrongHeader_IsRefused()
    {
        foreach (var kind in Enum.GetValues<ExplicitCoding>())
        {
            var bytes = FlacFrameBuilder.Header(FieldsFor(kind));
            for (var length = 0; length < bytes.Length; length++)
            {
                await Assert.That(FlacFrameHeader.TryParse(bytes.AsSpan(0, length), Information(), out _)).IsFalse();
            }
        }

        foreach (var wrong in WrongFields())
        {
            await Assert.That(FlacFrameHeader.TryParse(FlacFrameBuilder.Header(wrong), Information(), out _)).IsFalse();
        }

        await Assert.That(FlacFrameHeader.TryParse(BadNumber(0x80, 0x00), Information(), out _)).IsFalse();
        await Assert.That(FlacFrameHeader.TryParse(BadNumber(0xFF, 0x80), Information(), out _)).IsFalse();
        await Assert.That(FlacFrameHeader.TryParse(BadNumber(0xC0, 0x00), Information(), out _)).IsFalse();
        await Assert.That(FlacFrameHeader.TryParse(BadNumber(0xC0, 0xC0), Information(), out _)).IsFalse();
    }

    /// <summary>Checks that stream information that is too short or impossible is refused and a good block is read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_StreamInformation_RefusesWhatIsImpossible()
    {
        var good = FlacFrameBuilder.StreamInformation(StreamRate, 0x02, StreamBits, 0x100, 0x10, 0x1000);

        await Assert.That(FlacStreamInformation.Parse(good)).IsNotNull();
        await Assert.That(FlacStreamInformation.Parse(good.AsSpan(0, good.Length - 1))).IsNull();
        await Assert.That(FlacStreamInformation.Parse(FlacFrameBuilder.StreamInformation(0, 0x02, StreamBits, 0, 0x10, 0x1000))).IsNull();
        await Assert.That(FlacStreamInformation.Parse(FlacFrameBuilder.StreamInformation(StreamRate, 0x02, StreamBits, 0, 0x08, 0x1000))).IsNull();
        await Assert.That(FlacStreamInformation.Parse(FlacFrameBuilder.StreamInformation(StreamRate, 0x02, StreamBits, 0, 0x1000, 0x10))).IsNull();
    }

    /// <summary>Makes the header fields of a way of coding a block size or rate.</summary>
    /// <param name="kind">The way of coding.</param>
    /// <returns>The fields.</returns>
    private static FlacHeaderFields FieldsFor(ExplicitCoding kind) => kind switch
    {
        ExplicitCoding.BlockSixteenBits => new(BlockSizeLong, Rate44100, 0, Size16, 0) { BlockExtra = [0x01, 0xFF] },
        ExplicitCoding.RateKilohertz => new(BlockSizeShort, RateKilohertz, 0, Size16, 0) { BlockExtra = [0x0F], RateExtra = [0x2C] },
        ExplicitCoding.RateHertz => new(BlockSizeShort, RateHertz, 0, Size16, 0) { BlockExtra = [0x0F], RateExtra = [0xAC, 0x44] },
        _ => new(BlockSizeShort, RateTens, 0, Size16, 0) { BlockExtra = [0x0F], RateExtra = [0x11, 0x12] },
    };

    /// <summary>Makes header fields that each break a rule of the format.</summary>
    /// <returns>The fields.</returns>
    private static FlacHeaderFields[] WrongFields() =>
    [
        new(0x00, Rate44100, 0, Size16, 0),
        new(BlockSizeShort, RateForbidden, 0, Size16, 0) { BlockExtra = [0x0F] },
        new(BlockSizeShort, Rate44100, AssignmentReserved, Size16, 0) { BlockExtra = [0x0F] },
        new(BlockSizeShort, Rate44100, 0, SizeReserved, 0) { BlockExtra = [0x0F] },
        new(BlockSizeShort, Rate44100, 0, Size16, 0) { BlockExtra = [0x0F], ReservedBit = 1 },
        new(BlockSizeShort, RateKilohertz, 0, Size16, 0) { BlockExtra = [0x0F], RateExtra = [0x00] },
    ];

    /// <summary>Builds a header whose number starts with two given bytes, with a correct check.</summary>
    /// <param name="first">The first byte of the number.</param>
    /// <param name="second">The second byte of the number.</param>
    /// <returns>The header bytes.</returns>
    private static byte[] BadNumber(byte first, byte second)
    {
        byte[] body = [SyncFirst, SyncSecond, ShortBlockAndRate, MonoSixteen, first, second, 0x0F, 0x00, 0x00, 0x00];
        return [.. body, CyclicRedundancyCheck8.Compute(body)];
    }

    /// <summary>Reads the stream information the header tests refer to.</summary>
    /// <returns>The stream information.</returns>
    private static FlacStreamInformation Information() =>
        Required.Value(FlacStreamInformation.Parse(FlacFrameBuilder.StreamInformation(StreamRate, 0x02, StreamBits, 0, 0x10, 0x1000)));
}
