// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks Windows cursor directory fields, bitmap layout, and generated round trips.</summary>
public sealed class CursorEncoderTests
{
    /// <summary>The width of the reference cursor.</summary>
    private const int ExampleWidth = 3;

    /// <summary>The height of the reference cursor.</summary>
    private const int ExampleHeight = 2;

    /// <summary>The width bound for generated cursors.</summary>
    private const int FuzzMaximumWidth = 65;

    /// <summary>The height bound for generated cursors.</summary>
    private const int FuzzMaximumHeight = 33;

    /// <summary>The number of generated cursors to test.</summary>
    private const int FuzzCases = 96;

    /// <summary>The fixed seed for generated cursors.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>Gets the top-down source samples for a cursor with mixed opacity.</summary>
    private static ReadOnlySpan<byte> ExamplePixels =>
    [
        0x11, 0x22, 0x33, 0x00, 0x44, 0x55, 0x66, 0x80, 0x77, 0x88, 0x99, 0xFF,
        0xAB, 0xCD, 0xEF, 0xFF, 0x21, 0x43, 0x65, 0x00, 0x87, 0xA9, 0xCB, 0x80,
    ];

    /// <summary>Gets the CUR directory and the required fields of its bitmap header.</summary>
    private static ReadOnlySpan<byte> ExpectedHeader =>
    [

        // Reserved, file type, and count.
        0x00, 0x00, 0x02, 0x00, 0x01, 0x00,

        // Width, height, palette size, reserved, hotspot (2, 1), length 72, and offset 22.
        0x03, 0x02, 0x00, 0x00, 0x02, 0x00, 0x01, 0x00,
        0x48, 0x00, 0x00, 0x00, 0x16, 0x00, 0x00, 0x00,

        // Header length 40, width 3, combined height 4, one plane, 32 bits, uncompressed.
        0x28, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
        0x04, 0x00, 0x00, 0x00, 0x01, 0x00, 0x20, 0x00,
        0x00, 0x00, 0x00, 0x00,
    ];

    /// <summary>Gets the bottom-up BGRA rows and their padded one-bit opacity mask.</summary>
    private static ReadOnlySpan<byte> ExpectedRaster =>
    [
        0xEF, 0xCD, 0xAB, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xCB, 0xA9, 0x87, 0x80,
        0x00, 0x00, 0x00, 0x00, 0x66, 0x55, 0x44, 0x80, 0x99, 0x88, 0x77, 0xFF,
        0x40, 0x00, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00,
    ];

    /// <summary>Verifies the standalone file layout without relying on the cursor decoder.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_KnownFrame_WritesHotspotAndBottomUpBitmap(CancellationToken cancellationToken)
    {
        const int RasterStart = 62;
        var frame = new CursorFrame(new(ExampleWidth, ExampleHeight), ExampleWidth - 1, ExampleHeight - 1);
        var writer = new ArrayBufferWriter<byte>();
        CursorEncoder.Encode(ExamplePixels, frame, writer, cancellationToken);

        await Assert.That(writer.WrittenSpan.StartsWith(ExpectedHeader)).IsTrue();
        await Assert.That(writer.WrittenSpan[RasterStart..].SequenceEqual(ExpectedRaster)).IsTrue();
    }

    /// <summary>Verifies that a dimension of 256 uses the zero directory byte and retains its edge hotspot.</summary>
    /// <param name="cancellationToken">Cancels encoding and reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MaximumWidth_UsesZeroDirectoryByte(CancellationToken cancellationToken)
    {
        const int MaximumWidth = byte.MaxValue + 1;
        const int WidthOffset = 6;
        var frame = new CursorFrame(new(MaximumWidth, 1), MaximumWidth - 1, 0);
        var pixels = new byte[frame.Size.RedGreenBlueAlphaByteCount];
        var writer = new ArrayBufferWriter<byte>();
        CursorEncoder.Encode(pixels, frame, writer, cancellationToken);

        await Assert.That(writer.WrittenSpan[WidthOffset]).IsEqualTo((byte)0);
        var decoded = new byte[pixels.Length];
        await Assert.That(CursorImages.Decode(writer.WrittenMemory, 0, decoded, cancellationToken)).IsEqualTo(frame);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Rejects a hotspot outside either axis without emitting a file header.</summary>
    /// <param name="x">The hotspot column.</param>
    /// <param name="y">The hotspot row.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1, 0)]
    [Arguments(0, -1)]
    [Arguments(ExampleWidth, 0)]
    [Arguments(0, ExampleHeight)]
    public async Task Encode_HotspotOutsideFrame_LeavesWriterEmpty(int x, int y, CancellationToken cancellationToken)
    {
        var frame = new CursorFrame(new(ExampleWidth, ExampleHeight), x, y);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => CursorEncoder.Encode(ExamplePixels, frame, writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Verifies that pre-cancellation leaves the writer unchanged.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_AlreadyCancelled_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var frame = new CursorFrame(new(ExampleWidth, ExampleHeight), 0, 0);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => CursorEncoder.Encode(ExamplePixels, frame, writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated cursor pixels and both hotspot coordinates through the decoder.</summary>
    /// <param name="cancellationToken">Cancels test cases, encoding, and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Encode_GeneratedFrames_RoundTripsNormalizedPixelsAndHotspot(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, FuzzMaximumWidth], Gen.Int[1, FuzzMaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Select(
                Gen.Byte.Array[size.RedGreenBlueAlphaByteCount],
                Gen.Int[0, size.Width - 1],
                Gen.Int[0, size.Height - 1],
                (pixels, x, y) => new SampleCursor(new(size, x, y), pixels)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Asserts that the encoder preserves visible colour and canonicalizes transparent pixels.</summary>
    /// <param name="sample">The generated cursor frame and pixels.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    private static async Task AssertRoundTripAsync(SampleCursor sample, CancellationToken cancellationToken)
    {
        var (frame, pixels) = sample;
        var writer = new ArrayBufferWriter<byte>();
        CursorEncoder.Encode(pixels, frame, writer, cancellationToken);
        var decoded = new byte[pixels.Length];
        await Assert.That(CursorImages.Decode(writer.WrittenMemory, 0, decoded, cancellationToken)).IsEqualTo(frame);
        await Assert.That(MatchesNormalizedPixels(decoded, pixels)).IsTrue();
    }

    /// <summary>Compares every decoded pixel with the source after transparency normalization.</summary>
    /// <param name="decoded">The decoded RGBA8 pixels.</param>
    /// <param name="source">The source RGBA8 pixels, of the same length.</param>
    /// <returns>Whether all samples match after clearing hidden RGB.</returns>
    private static bool MatchesNormalizedPixels(ReadOnlySpan<byte> decoded, ReadOnlySpan<byte> source)
    {
        const int AlphaOffset = ImageSize.PixelBytes - 1;
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            var input = source.Slice(offset, ImageSize.PixelBytes);
            var output = decoded.Slice(offset, ImageSize.PixelBytes);
            if (input[AlphaOffset] == 0 ? BinaryPrimitives.ReadUInt32LittleEndian(output) != 0 : !input.SequenceEqual(output))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A generated RGBA8 cursor and its hotspot.</summary>
    /// <param name="Frame">The dimensions and hotspot.</param>
    /// <param name="Pixels">The packed RGBA8 raster.</param>
    private sealed record SampleCursor(CursorFrame Frame, byte[] Pixels);
}
