// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks SGI channel layout, orientation and malformed row handling.</summary>
public sealed class SgiImageTests
{
    /// <summary>The number of bytes before SGI image data or offset tables.</summary>
    private const int HeaderLength = 512;

    /// <summary>The width of the fixture images.</summary>
    private const int FixtureWidth = 127;

    /// <summary>The height of the fixture images.</summary>
    private const int FixtureHeight = 97;

    /// <summary>The width of the synthetic rows.</summary>
    private const int RowWidth = 4;

    /// <summary>The width field offset in the SGI header.</summary>
    private const int WidthOffset = 6;

    /// <summary>The offset of the row dimension.</summary>
    private const int HeightOffset = 8;

    /// <summary>The offset of the largest possible sample.</summary>
    private const int MaximumSampleOffset = 16;

    /// <summary>The RGB fixture stored without compression.</summary>
    private const string VerbatimFixture = "image-sgi-rgb-verbatim.sgi";

    /// <summary>The RGBA fixture using eight-bit run-length encoding.</summary>
    private const string RedGreenBlueAlphaFixture = "image-sgi-rgba-rle.sgi";

    /// <summary>The grayscale fixture using sixteen-bit run-length encoding.</summary>
    private const string GrayFixture = "image-sgi-gray16-rle.sgi";

    /// <summary>Matches FFmpeg's decoded samples, with full-range rounding for sixteen-bit grayscale.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(VerbatimFixture)]
    [Arguments(RedGreenBlueAlphaFixture)]
    [Arguments(GrayFixture)]
    public async Task Decode_IndependentFixture_MatchesExpectedPixels(string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount + 1];
        await Assert.That(size).IsEqualTo(new(FixtureWidth, FixtureHeight));
        await Assert.That(ImageDecoders.Decode(source, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels.AsSpan(0, size.RedGreenBlueAlphaByteCount)))).IsEqualTo(expected.Trim());
        await Assert.That(pixels[^1]).IsEqualTo((byte)0);
    }

    /// <summary>Reads the least and greatest sixteen-bit values as black and white.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_VerbatimGray16_NormalizesBigEndianSamples(CancellationToken cancellationToken)
    {
        var source = CreateImage(0, sizeof(ushort), 1, 0, [0x00, 0x00, 0x00, 0x81, 0xAA, 0x00, 0xFF, 0xFF]);
        var pixels = new byte[new ImageSize(RowWidth, 1).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        byte[] expected = [0x00, 0x00, 0x00, 0xFF, 0x01, 0x01, 0x01, 0xFF, 0xA9, 0xA9, 0xA9, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Allows independent table entries to refer to the same mix of literal and repeated samples.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SharedEncodedRows_ReadsLiteralAndRepeatedSamples(CancellationToken cancellationToken)
    {
        const int Height = 2;
        var source = CreateImage(1, 1, Height, Height, [0x82, 0x10, 0x20, 0x02, 0x30, 0x00]);
        var pixels = new byte[new ImageSize(RowWidth, Height).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        byte[] row = [0x10, 0x10, 0x10, 0xFF, 0x20, 0x20, 0x20, 0xFF, 0x30, 0x30, 0x30, 0xFF, 0x30, 0x30, 0x30, 0xFF];
        byte[] expected = [.. row, .. row];
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Accepts a full row without a zero command only at the declared byte boundary.</summary>
    /// <param name="sampleBytes">The width of each command and sample.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)1)]
    [Arguments((byte)sizeof(ushort))]
    public async Task Decode_NoRowTerminator_UsesDeclaredRowLength(byte sampleBytes, CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> payload = sampleBytes == 1 ? [0x04, 0x21] : [0x00, 0x04, 0x21, 0x21];
        var source = CreateImage(1, sampleBytes, 1, 1, payload);
        var pixels = new byte[new ImageSize(RowWidth, 1).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        byte[] expected = [0x21, 0x21, 0x21, 0xFF, 0x21, 0x21, 0x21, 0xFF, 0x21, 0x21, 0x21, 0xFF, 0x21, 0x21, 0x21, 0xFF];
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects a partial sixteen-bit command even after writing the declared number of pixels.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PartialWideTerminator_Throws(CancellationToken cancellationToken)
    {
        var source = CreateImage(1, sizeof(ushort), 1, 1, [0x00, 0x04, 0x21, 0x21, 0x00]);
        var pixels = new byte[new ImageSize(RowWidth, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a stored row that is too short or has a run that would overrun the destination.</summary>
    /// <param name="command">The first RLE run command.</param>
    /// <param name="rowLength">The length recorded for the row.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x05, 0x03U)]
    [Arguments(0x03, 0x03U)]
    [Arguments(0x84, 0x03U)]
    [Arguments(0x04, 0x01U)]
    [Arguments(0x04, 0x04U)]
    public async Task Decode_BadRunLength_Throws(int command, uint rowLength, CancellationToken cancellationToken)
    {
        var source = CreateImage(1, 1, 1, 1, [(byte)command, 0x21, 0x00, 0x00]);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(HeaderLength + sizeof(uint)), rowLength);
        var pixels = new byte[new ImageSize(RowWidth, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a row pointing into its own offset table or beyond the file.</summary>
    /// <param name="offset">The malformed absolute row offset.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((uint)HeaderLength)]
    [Arguments(uint.MaxValue)]
    public async Task Decode_BadRowOffset_Throws(uint offset, CancellationToken cancellationToken)
    {
        var source = CreateImage(1, 1, 1, 1, [0x04, 0x21, 0x00]);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(HeaderLength), offset);
        var pixels = new byte[new ImageSize(RowWidth, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a file truncated before its verbatim data or run-length tables end.</summary>
    /// <param name="storage">The storage mode in the incomplete image.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)1)]
    public async Task Decode_TruncatedData_Throws(byte storage, CancellationToken cancellationToken)
    {
        var source = CreateImage(storage, 1, 1, 0, []);
        var pixels = new byte[new ImageSize(RowWidth, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects unsupported depths, out-of-range fields and mismatched channel planes.</summary>
    /// <param name="offset">The header byte to alter.</param>
    /// <param name="value">The malformed value.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x02, 0x02)]
    [Arguments(0x03, 0x00)]
    [Arguments(0x03, 0x03)]
    [Arguments(0x05, 0x04)]
    [Arguments(0x07, 0x00)]
    [Arguments(0x09, 0x00)]
    [Arguments(0x0B, 0x00)]
    [Arguments(0x0B, 0x03)]
    [Arguments(0x6B, 0x04)]
    public async Task GetSize_BadHeader_Throws(int offset, int value, CancellationToken cancellationToken)
    {
        var source = CreateImage(0, 1, 1, 0, []);
        source[offset] = (byte)value;
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects obsolete non-direct colormaps and channel layouts with no defined RGBA mapping.</summary>
    /// <param name="channels">The channel count in the header.</param>
    /// <param name="colorMap">The colormap value in the header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)1, (byte)2)]
    [Arguments((byte)2, (byte)0)]
    public async Task GetSize_UnsupportedChannelLayout_Throws(byte channels, byte colorMap, CancellationToken cancellationToken)
    {
        var source = CreateImage(0, 1, 1, 0, []);
        const int DimensionLowOffset = 5;
        const int ChannelsLowOffset = 11;
        const int ColorMapLowOffset = 107;
        const byte VolumeDimensions = 3;
        source[DimensionLowOffset] = VolumeDimensions;
        source[ChannelsLowOffset] = channels;
        source[ColorMapLowOffset] = colorMap;
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks the exact samples and truncation handling for bounded random run lengths.</summary>
    /// <param name="sampleBytes">The encoded sample width to exercise.</param>
    /// <param name="cancellationToken">Cancels the fuzz test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)1)]
    [Arguments((byte)sizeof(ushort))]
    public async Task Decode_SeededRuns_MatchesSamplesAndRejectsTruncation(byte sampleBytes, CancellationToken cancellationToken)
    {
        const int Seed = 0x534749;
        const int Iterations = 32;
        const int MaximumRun = 127;
        var random = new SeededRandom(Seed);
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var width = random.Next(1, MaximumRun + 1);
            var (source, expected) = CreateRandomRun(random, width, sampleBytes, (iteration & 1) == 0);
            var pixels = new byte[expected.Length];
            _ = ImageDecoders.Decode(source, pixels, cancellationToken);
            await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
            var truncated = source.AsMemory(0, random.Next(HeaderLength, source.Length));
            await Assert.That(() => ImageDecoders.Decode(truncated, pixels, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Creates one random run and computes its expected grayscale pixels.</summary>
    /// <param name="random">The deterministic sample generator.</param>
    /// <param name="width">The number of samples in the run.</param>
    /// <param name="sampleBytes">The encoded sample width.</param>
    /// <param name="literal">Whether the run contains distinct samples.</param>
    /// <returns>The SGI file and reference output.</returns>
    private static RandomRun CreateRandomRun(SeededRandom random, int width, byte sampleBytes, bool literal)
    {
        const int LiteralFlag = 0x80;
        const int CommandAndTerminatorSamples = 2;
        const int RedGreenBlueAlphaBytes = 4;
        var byteCount = (literal ? width : 1) * sampleBytes;
        var payload = new byte[byteCount + (CommandAndTerminatorSamples * sampleBytes)];
        payload[sampleBytes - 1] = (byte)(width | (literal ? LiteralFlag : 0));
        var samples = payload.AsSpan(sampleBytes, byteCount);
        RandomData.Bytes(random.Next(int.MaxValue), byteCount).CopyTo(samples);
        var expected = new byte[width * RedGreenBlueAlphaBytes];
        for (var x = 0; x < width; x++)
        {
            var sample = samples[(literal ? x * sampleBytes : 0)..];
            var gray = sampleBytes == 1
                ? sample[0]
                : (byte)Math.Round(BinaryPrimitives.ReadUInt16BigEndian(sample) * (byte.MaxValue / (double)ushort.MaxValue));
            var pixel = expected.AsSpan(x * RedGreenBlueAlphaBytes, RedGreenBlueAlphaBytes);
            pixel.Fill(gray);
            pixel[^1] = byte.MaxValue;
        }

        var source = CreateImage(1, sampleBytes, 1, 1, payload);
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(WidthOffset), (ushort)width);
        return new(source, expected);
    }

    /// <summary>Writes an SGI grayscale header and optional table entries that share the encoded row.</summary>
    /// <param name="storage">The storage code.</param>
    /// <param name="sampleBytes">The sample width.</param>
    /// <param name="height">The number of image rows.</param>
    /// <param name="entries">The number of entries in each run-length table.</param>
    /// <param name="payload">The encoded samples following the header and tables.</param>
    /// <returns>The complete image file bytes.</returns>
    private static byte[] CreateImage(byte storage, byte sampleBytes, ushort height, int entries, ReadOnlySpan<byte> payload)
    {
        var tableBytes = entries * sizeof(uint);
        var pixelOffset = HeaderLength + (tableBytes * sizeof(ushort));
        var source = new byte[pixelOffset + payload.Length];
        ReadOnlySpan<byte> header = [0x01, 0xDA, 0x00, 0x01, 0x00, 0x02, 0x00, RowWidth, 0x00, 0x01, 0x00, 0x01];
        header.CopyTo(source);
        source[sizeof(ushort)] = storage;
        source[sizeof(ushort) + 1] = sampleBytes;
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(HeightOffset), height);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(MaximumSampleOffset), sampleBytes == 1 ? byte.MaxValue : ushort.MaxValue);
        for (var offset = HeaderLength; offset < HeaderLength + tableBytes; offset += sizeof(uint))
        {
            BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(offset), (uint)pixelOffset);
            BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(offset + tableBytes), (uint)payload.Length);
        }

        payload.CopyTo(source.AsSpan(pixelOffset));
        return source;
    }

    /// <summary>Pairs an encoded run with the independently scaled pixels.</summary>
    /// <param name="Source">The file containing the run.</param>
    /// <param name="Expected">The expected packed pixels.</param>
    private sealed record RandomRun(byte[] Source, byte[] Expected);
}
