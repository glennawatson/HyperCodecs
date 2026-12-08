// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the Part 1 writer against exact markers, generated rasters and rejected inputs.</summary>
public sealed class Jpeg2000EncoderTests
{
    /// <summary>Checks a hand-authored Annex A/B vector containing three empty packets.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeCodestream_MidpointRedGreenBlue_MatchesEmptyPacketVector(CancellationToken token)
    {
        const string Expected =
            "FF4FFF51002F000000000001000000010000000000000000000000400000004000000000000000000003070101070101070101"
            + "FF52000C00000001000004040001FF5C00044040FF90000A0000000000110001FF93000000FFD9";
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeCodestream([0x80, 0x80, 0x80, 0x00], new(1, 1), writer, token);
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks the Annex B packet and Annex C MQ bytes for a single positive coefficient of magnitude one.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeCodestream_SinglePositiveCoefficient_WritesMqTermination(CancellationToken token)
    {
        // The first packet has an included block, eight zero planes, one cleanup pass, and one MQ byte.
        ReadOnlySpan<byte> expected = [0xFF, 0x93, 0xC0, 0x21, 0x03, 0x00, 0x00, 0xFF, 0xD9];
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeCodestream([0x81, 0x80, 0x80, 0xFF], new(1, 1), writer, token);
        await Assert.That(writer.WrittenSpan.EndsWith(expected)).IsTrue();
    }

    /// <summary>Checks the last-box framing and the JP2 codestream's four components.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeJp2_StraightAlpha_WritesFinalCodestreamBox(CancellationToken token)
    {
        const int BoxOffset = 111;
        const int PayloadOffset = BoxOffset + (sizeof(uint) + sizeof(uint));
        const int ComponentCountOffset = PayloadOffset + 40;
        const ushort Components = 4;
        const uint CodestreamBox = 0x6A703263;
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeJp2([0x80, 0x80, 0x80, 0x80], new(1, 1), writer, token);
        var encoded = writer.WrittenMemory;
        await Assert.That(encoded.Span.StartsWith(Jpeg2000Image.Jp2Signature)).IsTrue();
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(encoded.Span[BoxOffset..])).IsEqualTo(0U);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(encoded.Span[(BoxOffset + sizeof(uint))..])).IsEqualTo(CodestreamBox);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(encoded.Span[ComponentCountOffset..])).IsEqualTo(Components);
        await Assert.That(encoded.Span.EndsWith(Jpeg2000EncodeHeaders.EndMarker)).IsTrue();
    }

    /// <summary>Checks all significant bit planes and exact channel values across odd-sized tile edges.</summary>
    /// <param name="jp2">True to preserve alpha in a JP2 file; otherwise, compare raw RGB with opaque alpha.</param>
    /// <param name="token">Cancels generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Encode_GeneratedRasters_RoundtripPixels(bool jp2, CancellationToken token)
    {
        const int MaximumSide = Jpeg2000Encoder.TileSide + 7;
        const int Samples = 32;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (width, height) => new ImageSize(width, height));
        var cases = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Input(size, pixels)));
        await cases.SampleAsync(input => AssertRoundtripAsync(input, jp2, token), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Checks all padded stripes, SIMD tails and clipped tiles in a four-tile image.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeJp2_FourTiles_PreservesTransparentColor(CancellationToken token)
    {
        var size = new ImageSize(Jpeg2000Encoder.TileSide + 1, Jpeg2000Encoder.TileSide + 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < pixels.Length; index += ImageSize.PixelBytes)
        {
            pixels[index] = (byte)index;
            pixels[index + 1] = (byte)(index / ImageSize.PixelBytes);
        }

        await AssertRoundtripAsync(new(size, pixels), true, token);
    }

    /// <summary>Rejects incomplete input before appending a codestream header.</summary>
    /// <param name="token">Cancels generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeJp2_TruncatedPackedInput_LeavesOutputUntouched(CancellationToken token)
    {
        const int Side = 13;
        const int Samples = 32;
        const string Seed = "0N0XIzNsQ0O2";
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Gen.Int[0, pixels.Length - 1].SampleAsync(
            async length =>
        {
            var writer = new ArrayBufferWriter<byte>();
            await Assert.That(() => Jpeg2000Encoder.EncodeJp2(pixels.AsSpan(0, length), size, writer, token)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(writer.WrittenCount).IsEqualTo(0);
        },
            seed: Seed,
            iter: Samples,
            threads: 1);
    }

    /// <summary>Rejects a cancelled operation before writing a JP2 signature.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeJp2_PreCancelled_LeavesOutputUntouched()
    {
        var writer = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => Jpeg2000Encoder.EncodeJp2(pixels, new(1, 1), writer, token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Compares the output size and every reconstructed component with the input.</summary>
    /// <param name="input">The packed source raster.</param>
    /// <param name="jp2">Whether the file has an alpha association.</param>
    /// <param name="token">Cancels the encode and decode.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundtripAsync(Input input, bool jp2, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        if (jp2)
        {
            Jpeg2000Encoder.EncodeJp2(input.Pixels, input.Size, writer, token);
        }
        else
        {
            Jpeg2000Encoder.EncodeCodestream(input.Pixels, input.Size, writer, token);
        }

        var output = new byte[input.Pixels.Length];
        var size = Jpeg2000Image.Decode(writer.WrittenMemory, output, token);
        await Assert.That(size).IsEqualTo(input.Size);
        await Assert.That(Matches(input.Pixels, output, jp2)).IsTrue();
    }

    /// <summary>Compares RGB and the expected opacity for the selected representation.</summary>
    /// <param name="source">The input RGBA raster.</param>
    /// <param name="output">The decoded RGBA raster.</param>
    /// <param name="jp2">True if alpha is retained.</param>
    /// <returns>Whether the rasters match.</returns>
    private static bool Matches(ReadOnlySpan<byte> source, ReadOnlySpan<byte> output, bool jp2)
    {
        for (var index = 0; index < source.Length; index++)
        {
            var expected = jp2 || ((uint)index % ImageSize.PixelBytes) != ImageSize.PixelBytes - 1 ? source[index] : byte.MaxValue;
            if (output[index] != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A packed RGBA raster generated from bounded dimensions.</summary>
    /// <param name="Size">The source dimensions.</param>
    /// <param name="Pixels">The packed source pixels.</param>
    private sealed record Input(ImageSize Size, byte[] Pixels);
}
