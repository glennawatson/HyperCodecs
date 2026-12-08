// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.EmfPlus;

namespace HyperCodecs.Tests;

/// <summary>Checks EMF+ raster serialization and the managed reader's bitmap subset.</summary>
public sealed class EmfPlusEncoderTests
{
    /// <summary>The width and height of the fixed four-pixel example.</summary>
    private const int ExampleSide = 2;

    /// <summary>The dimension used for the doubled viewport.</summary>
    private const int DoubleSide = 4;

    /// <summary>The offset of the original EMF header's file length.</summary>
    private const int FileLengthOffset = 48;

    /// <summary>The offset of the opening EMF+ comment after the original EMF header.</summary>
    private const int SettingsCommentOffset = 88;

    /// <summary>The offset of the bitmap comment in the fixed example.</summary>
    private const int BitmapCommentOffset = 184;

    /// <summary>The encoded length of the fixed four-pixel example.</summary>
    private const int ExampleFileLength = 392;

    /// <summary>The largest generated image width, allowing a SIMD tail and multiple writer blocks.</summary>
    private const int MaximumWidth = 137;

    /// <summary>The largest generated image height.</summary>
    private const int MaximumHeight = 71;

    /// <summary>The number of bounded random bitmap cases.</summary>
    private const int FuzzCases = 96;

    /// <summary>The fixed CsCheck seed for reproducible failures.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>Gets the four input pixels, including color behind zero alpha.</summary>
    private static ReadOnlySpan<byte> ExamplePixels =>
    [
        0x11, 0x22, 0x33, 0x00, 0x44, 0x55, 0x66, 0x7F,
        0x77, 0x88, 0x99, 0xFF, 0xAA, 0xBB, 0xCC, 0x01,
    ];

    /// <summary>Gets the expected opening comment, header, and pixel drawing settings.</summary>
    private static ReadOnlySpan<uint> SettingsWords =>
    [
        0x46, 0x60, 0x54, 0x2B464D45,
        0x4001, 0x1C, 0x10, 0xDBC01001, 1, 0x64, 0x64,
        0x00024030, 0x10, 0x04, 0x3F800000,
        0x00054021, 0x0C, 0,
        0x00044022, 0x0C, 0,
        0x00014023, 0x0C, 0,
    ];

    /// <summary>Gets the exact comment, Object and bitmap fields from the EMF and EMF+ layouts.</summary>
    private static ReadOnlySpan<uint> BitmapWords =>
    [
        0x46, 0x48, 0x3C, 0x2B464D45, 0x05004008, 0x38, 0x2C,
        0xDBC01001, 0x01, 0x02, 0x02, 0x08, 0x0026200A, 0,
        0x00112233, 0x7F445566, 0xFF778899, 0x01AABBCC,
    ];

    /// <summary>Gets the image attributes, DrawImage and EOF records of the fixed example.</summary>
    private static ReadOnlySpan<uint> DrawingWords =>
    [
        0x46, 0x74, 0x68, 0x2B464D45,
        0x08014008, 0x24, 0x18, 0xDBC01001, 0, 0x04, 0, 1, 0,
        0x401A, 0x34, 0x28, 1, 0x02, 0, 0, 0x40000000, 0x40000000, 0, 0, 0x40000000, 0x40000000,
        0x4002, 0x0C, 0,
        0x0E, 0x14, 0, 0x10, 0x14,
    ];

    /// <summary>Verifies the external record layout, BGRA bytes and straight alpha independently of the reader.</summary>
    /// <param name="cancellationToken">Cancels encoding and the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_FourPixels_WritesExactBitmapAndDrawRecords(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        EmfPlusEncoder.Encode(ExamplePixels, new(ExampleSide, ExampleSide), writer, cancellationToken);
        await Assert.That(writer.WrittenCount).IsEqualTo(ExampleFileLength);
        var length = BinaryPrimitives.ReadInt32LittleEndian(writer.WrittenSpan[FileLengthOffset..]);
        await Assert.That(length).IsEqualTo(ExampleFileLength);
        var bitmapBytes = BitmapWords.Length * sizeof(uint);
        await Assert.That(MatchesWords(writer.WrittenSpan[SettingsCommentOffset..], SettingsWords)).IsTrue();
        await Assert.That(MatchesWords(writer.WrittenSpan[BitmapCommentOffset..], BitmapWords)).IsTrue();
        await Assert.That(MatchesWords(writer.WrittenSpan[(BitmapCommentOffset + bitmapBytes)..], DrawingWords)).IsTrue();
    }

    /// <summary>Checks that stretching doubles each pixel without blending its alpha or hidden color.</summary>
    /// <param name="cancellationToken">Cancels encoding, drawing, and the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_DoubledViewport_RepeatsEachPixel(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        EmfPlusEncoder.Encode(ExamplePixels, new(ExampleSide, ExampleSide), writer, cancellationToken);
        var viewport = new ImageSize(DoubleSide, DoubleSide);
        var bitmap = new byte[viewport.RedGreenBlueAlphaByteCount];
        EmfPlusRenderer.Render(writer.WrittenSpan, viewport, bitmap, cancellationToken);

        ReadOnlySpan<uint> expected =
        [
            0x00332211, 0x00332211, 0x7F665544, 0x7F665544,
            0x00332211, 0x00332211, 0x7F665544, 0x7F665544,
            0xFF998877, 0xFF998877, 0x01CCBBAA, 0x01CCBBAA,
            0xFF998877, 0xFF998877, 0x01CCBBAA, 0x01CCBBAA,
        ];
        await Assert.That(MatchesWords(bitmap, expected)).IsTrue();
    }

    /// <summary>Checks bit-exact round trips for generated small images including SIMD tails.</summary>
    /// <param name="cancellationToken">Cancels processing generated inputs.</param>
    /// <returns>A task representing the asynchronous property check.</returns>
    [Test]
    public Task Encode_GeneratedPixels_PreservesEveryRedGreenBlueAlphaByte(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Select(Gen.Byte.Array[size.RedGreenBlueAlphaByteCount], pixels => new RasterSample(size, pixels)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Checks that cancellation before writing does not modify the destination.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_CancelledToken_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancellation.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();
        var size = new ImageSize(ExampleSide, ExampleSide);
        await Assert.That(() => EmfPlusEncoder.Encode(ExamplePixels, size, writer, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that the render output equals the complete generated input.</summary>
    /// <param name="sample">The generated image.</param>
    /// <param name="cancellationToken">Cancels encoding and drawing.</param>
    /// <returns>A task representing the asynchronous property assertion.</returns>
    private static async Task AssertRoundTripAsync(RasterSample sample, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        var output = new byte[sample.Pixels.Length];
        EmfPlusEncoder.Encode(sample.Pixels, sample.Size, writer, cancellationToken);
        EmfPlusRenderer.Render(writer.WrittenSpan, sample.Size, output, cancellationToken);
        await Assert.That(output.AsSpan().SequenceEqual(sample.Pixels)).IsTrue();
    }

    /// <summary>Compares an encoded field sequence to independent little-endian reference words.</summary>
    /// <param name="encoded">The source bytes at the tested offset.</param>
    /// <param name="expected">The expected DWORDs in file order.</param>
    /// <returns>Whether all expected words match.</returns>
    private static bool MatchesWords(ReadOnlySpan<byte> encoded, ReadOnlySpan<uint> expected)
    {
        foreach (var word in expected)
        {
            if (encoded.Length < sizeof(uint) || BinaryPrimitives.ReadUInt32LittleEndian(encoded) != word)
            {
                return false;
            }

            encoded = encoded[sizeof(uint)..];
        }

        return true;
    }

    /// <summary>A bounded, randomly generated RGBA8 image.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The packed straight-alpha samples.</param>
    private sealed record RasterSample(ImageSize Size, byte[] Pixels);
}
