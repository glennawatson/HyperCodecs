// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;
using HyperCodecs.Video.Avi;

namespace HyperCodecs.Tests;

/// <summary>Checks the AVI 1.0 headers, frame data and argument guards.</summary>
public sealed class AviEncoderTests
{
    /// <summary>The width and height of the example frames.</summary>
    private const int ExampleDimension = 2;

    /// <summary>The frame-rate numerator of the NTSC example.</summary>
    private const uint NtscNumerator = 30_000;

    /// <summary>The frame-rate denominator of the NTSC example.</summary>
    private const uint NtscDenominator = 1001;

    /// <summary>A rate that overflows dwMaxBytesPerSec for a large frame.</summary>
    private const uint VeryHighFrameRate = 100_000;

    /// <summary>The number of preceding AVI bytes in the fixture.</summary>
    private const int FirstFrameOffset = 224;

    /// <summary>The total number of bytes in a fixture frame chunk.</summary>
    private const int FixtureChunkLength = 24;

    /// <summary>The byte offset of AVIMAINHEADER in the fixture.</summary>
    private const int MainHeaderOffset = 24;

    /// <summary>The byte offset of AVISTREAMHEADER in the fixture.</summary>
    private const int StreamHeaderOffset = 100;

    /// <summary>The byte offset of BITMAPINFOHEADER in the fixture.</summary>
    private const int FormatOffset = 164;

    /// <summary>The offset of the fixture's movi LIST header.</summary>
    private const int MoviOffset = 212;

    /// <summary>The offset at which the expected index starts.</summary>
    private const int IndexOffset = 272;

    /// <summary>The smallest frame count that needs a second index write block.</summary>
    private const int MultiBlockIndexCount = 1025;

    /// <summary>The dimension whose squared RGBA length overflows the supported span size.</summary>
    private const int OversizeFrameDimension = 24_000;

    /// <summary>The dimension producing a large but representable frame length.</summary>
    private const int LargeFrameDimension = 16_384;

    /// <summary>The frame count producing a RIFF payload beyond a 32-bit size.</summary>
    private const int TooManyLargeFrames = 4;

    /// <summary>The length in bytes of an index entry.</summary>
    private const int IndexEntryLength = 16;

    /// <summary>The file-relative start of the last index entry in the multi-block example.</summary>
    private const int LastIndexEntryOffset = 28_916;

    /// <summary>Verifies AVI structure, exact rational timing, bottom-up RGB32 samples and seeking offsets.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TwoFrames_WritesReferenceChunks(CancellationToken cancellationToken)
    {
        ReadOnlyMemory<byte>[] frames =
        [
            new byte[] { 0x01, 0x02, 0x03, 0x00, 0x04, 0x05, 0x06, 0xFF, 0x07, 0x08, 0x09, 0x00, 0x0A, 0x0B, 0x0C, 0x80 },
            new byte[] { 0x11, 0x12, 0x13, 0x00, 0x14, 0x15, 0x16, 0x80, 0x17, 0x18, 0x19, 0xFF, 0x1A, 0x1B, 0x1C, 0x00 },
        ];

        var writer = new ArrayBufferWriter<byte>();
        AviEncoder.Encode(frames, new(ExampleDimension, ExampleDimension), new(NtscNumerator, NtscDenominator), writer, cancellationToken);
        await Assert.That(CheckHeaders(writer.WrittenSpan)).IsTrue();
        await Assert.That(CheckFrames(writer.WrittenSpan)).IsTrue();
        await Assert.That(writer.WrittenSpan[IndexOffset..].SequenceEqual<byte>([
            .."idx1"u8, 0x20, 0, 0, 0,
            .."00db"u8, 0x10, 0, 0, 0, 0x04, 0, 0, 0, 0x10, 0, 0, 0,
            .."00db"u8, 0x10, 0, 0, 0, 0x1C, 0, 0, 0, 0x10, 0, 0, 0,
        ])).IsTrue();
    }

    /// <summary>Verifies that the last entry retains its relative offset across index write blocks.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_ManyFrames_WritesIndexAcrossBlocks(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        var frames = new ReadOnlyMemory<byte>[MultiBlockIndexCount];
        Array.Fill(frames, new byte[size.RedGreenBlueAlphaByteCount]);
        var writer = new ArrayBufferWriter<byte>();
        AviEncoder.Encode(frames, size, new(1, 1), writer, cancellationToken);
        await Assert.That(writer.WrittenSpan.Slice(LastIndexEntryOffset, IndexEntryLength).SequenceEqual<byte>([
            .."00db"u8, 0x10, 0, 0, 0, 0x04, 0x30, 0, 0, 0x04, 0, 0, 0,
        ])).IsTrue();
    }

    /// <summary>Verifies that an invalid later frame leaves a forward-only writer untouched.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_LaterFrameHasWrongLength_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        ReadOnlyMemory<byte>[] frames = [new byte[size.RedGreenBlueAlphaByteCount], ReadOnlyMemory<byte>.Empty];
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => AviEncoder.Encode(frames, size, new(1, 1), writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Verifies that a pre-cancelled encode does not start writing.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var size = new ImageSize(1, 1);
        ReadOnlyMemory<byte>[] frames = [new byte[size.RedGreenBlueAlphaByteCount]];
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => AviEncoder.Encode(frames, size, new(1, 1), writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Verifies that invalid classic AVI geometry and sizes fail before output.</summary>
    /// <param name="width">The proposed frame width.</param>
    /// <param name="height">The proposed frame height.</param>
    /// <param name="frames">The proposed frame count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1, 1)]
    [Arguments(1, -1, 1)]
    [Arguments(short.MaxValue + 1, 1, 1)]
    [Arguments(1, short.MaxValue + 1, 1)]
    [Arguments(1, 1, 0)]
    [Arguments(OversizeFrameDimension, OversizeFrameDimension, 1)]
    [Arguments(LargeFrameDimension, LargeFrameDimension, TooManyLargeFrames)]
    public async Task Create_InvalidGeometry_Throws(int width, int height, int frames) =>
        await Assert.That(() => AviLayout.Create(new(width, height), frames, new(1, 1))).Throws<ArgumentOutOfRangeException>();

    /// <summary>Verifies that invalid or unrepresentable AVI frame rates are rejected.</summary>
    /// <param name="numerator">The frame-rate numerator.</param>
    /// <param name="denominator">The frame-rate denominator.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 1U)]
    [Arguments(1U, 0U)]
    [Arguments(uint.MaxValue, 1U)]
    [Arguments(1U, uint.MaxValue)]
    [Arguments(VeryHighFrameRate, 1U)]
    public async Task Create_InvalidTiming_Throws(uint numerator, uint denominator) =>
        await Assert.That(() => AviLayout.Create(new(LargeFrameDimension, 1), 1, new(numerator, denominator))).Throws<ArgumentOutOfRangeException>();

    /// <summary>Verifies that the scalar tail agrees with vector conversion and zeros every unused byte.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyBlueGreenRedUnused_MixedVectorAndTail_MatchesScalarOutput()
    {
        byte[] source = [
            0x01, 0xA1, 0xB1, 0xC1, 0x02, 0xA2, 0xB2, 0xC2,
            0x03, 0xA3, 0xB3, 0xC3, 0x04, 0xA4, 0xB4, 0xC4,
            0x05, 0xA5, 0xB5, 0xC5,
        ];
        byte[] expected = [
            0xB1, 0xA1, 0x01, 0, 0xB2, 0xA2, 0x02, 0,
            0xB3, 0xA3, 0x03, 0, 0xB4, 0xA4, 0x04, 0,
            0xB5, 0xA5, 0x05, 0,
        ];
        var scalar = new byte[source.Length];
        var optimized = new byte[source.Length];
        AviRaster.CopyBlueGreenRedUnused(source, scalar, vectorize: false);
        AviRaster.CopyBlueGreenRedUnused(source, optimized, Vector128.IsHardwareAccelerated);
        await Assert.That(scalar.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(optimized.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the fixture's independently calculated AVI and DIB headers.</summary>
    /// <param name="file">The emitted AVI file.</param>
    /// <returns>Whether the mandatory headers match.</returns>
    private static bool CheckHeaders(ReadOnlySpan<byte> file) =>
        file[..MainHeaderOffset].SequenceEqual<byte>([
            .."RIFF"u8, 0x30, 0x01, 0, 0, .."AVI LIST"u8, 0xC0, 0, 0, 0, .."hdrl"u8,
        ])
        && file[MainHeaderOffset..StreamHeaderOffset].SequenceEqual<byte>([
            .."avih"u8, 0x38, 0, 0, 0, 0x57, 0x82, 0, 0, 0xD0, 0x02, 0, 0,
            0, 0, 0, 0, 0x10, 0, 0, 0, 0x02, 0, 0, 0, 0, 0, 0, 0,
            0x01, 0, 0, 0, 0x10, 0, 0, 0, 0x02, 0, 0, 0, 0x02, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            .."LIST"u8, 0x74, 0, 0, 0, .."strl"u8,
        ])
        && file[StreamHeaderOffset..FormatOffset].SequenceEqual<byte>([
            .."strh"u8, 0x38, 0, 0, 0, .."vids"u8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0xE9, 0x03, 0, 0, 0x30, 0x75, 0, 0, 0, 0, 0, 0, 0x02, 0, 0, 0,
            0x10, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0, 0x02, 0, 0x02, 0,
        ])
        && file[FormatOffset..MoviOffset].SequenceEqual<byte>([
            .."strf"u8, 0x28, 0, 0, 0, 0x28, 0, 0, 0, 0x02, 0, 0, 0, 0x02, 0, 0, 0,
            0x01, 0, 0x20, 0, 0, 0, 0, 0, 0x10, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        ])
        && file[MoviOffset..FirstFrameOffset].SequenceEqual<byte>([.."LIST"u8, 0x34, 0, 0, 0, .."movi"u8]);

    /// <summary>Checks both fixture video chunks against literal bottom-up BGRX samples.</summary>
    /// <param name="file">The emitted AVI file.</param>
    /// <returns>Whether both chunks match in playback order.</returns>
    private static bool CheckFrames(ReadOnlySpan<byte> file) =>
        file.Slice(FirstFrameOffset, FixtureChunkLength).SequenceEqual<byte>([
            .."00db"u8, 0x10, 0, 0, 0,
            0x09, 0x08, 0x07, 0, 0x0C, 0x0B, 0x0A, 0, 0x03, 0x02, 0x01, 0, 0x06, 0x05, 0x04, 0,
        ])
        && file.Slice(FirstFrameOffset + FixtureChunkLength, FixtureChunkLength).SequenceEqual<byte>([
            .."00db"u8, 0x10, 0, 0, 0,
            0x19, 0x18, 0x17, 0, 0x1C, 0x1B, 0x1A, 0, 0x13, 0x12, 0x11, 0, 0x16, 0x15, 0x14, 0,
        ]);
}
