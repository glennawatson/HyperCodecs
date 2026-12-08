// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Video.Avi;

namespace HyperCodecs.Tests;

/// <summary>Checks indexed AVI output over generated image geometry and pixels.</summary>
public sealed class AviEncoderFuzzTests
{
    /// <summary>The largest generated dimension.</summary>
    private const int MaximumDimension = 33;

    /// <summary>The largest generated frame count.</summary>
    private const int MaximumFrames = 5;

    /// <summary>The number of generated cases.</summary>
    private const int Cases = 96;

    /// <summary>The reproducible CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The offset of the first top-level list relative to the RIFF header.</summary>
    private const int FirstListOffset = 12;

    /// <summary>The number of bytes in a FourCC and size header.</summary>
    private const int ChunkHeaderLength = 8;

    /// <summary>The byte length of an idx1 entry.</summary>
    private const int IndexEntryLength = 16;

    /// <summary>The offset to dwOffset in an idx1 entry.</summary>
    private const int IndexOffsetField = 8;

    /// <summary>The offset to dwSize in an idx1 entry.</summary>
    private const int IndexSizeField = 12;

    /// <summary>The byte count of a 32-bit packed pixel.</summary>
    private const int PixelLength = 4;

    /// <summary>Verifies that every index entry locates the expected independently decoded frame.</summary>
    /// <param name="cancellationToken">Cancels the property checks.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Encode_GeneratedClip_EachIndexEntryLocatesExpectedPixels(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumDimension], Gen.Int[1, MaximumDimension], Gen.Int[1, MaximumFrames], static (width, height, count) => new ClipShape(new(width, height), count))
            .SelectMany(static shape => Gen.Byte.Array[shape.Size.RedGreenBlueAlphaByteCount * shape.Count].Select(pixels => new Clip(shape, pixels)))
            .SampleAsync(clip => AssertClipAsync(clip, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Encodes a clip and independently reads every indexed frame.</summary>
    /// <param name="clip">The generated frames.</param>
    /// <param name="cancellationToken">Cancels the test and encode.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    private static async Task AssertClipAsync(Clip clip, CancellationToken cancellationToken)
    {
        var (shape, pixels) = clip;
        var frameBytes = shape.Size.RedGreenBlueAlphaByteCount;
        var frames = new ReadOnlyMemory<byte>[shape.Count];
        for (var frame = 0; frame < frames.Length; frame++)
        {
            frames[frame] = pixels.AsMemory(frame * frameBytes, frameBytes);
        }

        var writer = new ArrayBufferWriter<byte>();
        AviEncoder.Encode(frames, shape.Size, new(1, 1), writer, cancellationToken);
        await Assert.That(ValidateMovie(writer.WrittenSpan, frames, shape.Size)).IsTrue();
    }

    /// <summary>Reads the top-level RIFF sizes and checks all indexed data chunks.</summary>
    /// <param name="file">The encoded file.</param>
    /// <param name="frames">The input frames in playback order.</param>
    /// <param name="size">The source dimensions.</param>
    /// <returns>Whether the file's advertised sizes and raster data are correct.</returns>
    private static bool ValidateMovie(ReadOnlySpan<byte> file, ReadOnlySpan<ReadOnlyMemory<byte>> frames, ImageSize size)
    {
        var movi = MoveToNextChunk(file[FirstListOffset..]);
        var index = MoveToNextChunk(movi);
        var moviPayload = movi[ChunkHeaderLength..];
        if (ReadChunkSize(file) != file.Length - ChunkHeaderLength || !moviPayload.StartsWith("movi"u8) || !index.StartsWith("idx1"u8))
        {
            return false;
        }

        var indexBytes = index[ChunkHeaderLength..];
        return ReadChunkSize(index) == indexBytes.Length && ValidateIndexEntries(moviPayload, indexBytes, frames, size);
    }

    /// <summary>Checks each entry's chunk identifier, payload length and sample data.</summary>
    /// <param name="movi">The file from the movi list type onward.</param>
    /// <param name="index">The sequence of index entries.</param>
    /// <param name="frames">The expected frames in playback order.</param>
    /// <param name="size">The source dimensions.</param>
    /// <returns>Whether the entries reference the expected consecutive movie frames.</returns>
    private static bool ValidateIndexEntries(ReadOnlySpan<byte> movi, ReadOnlySpan<byte> index, ReadOnlySpan<ReadOnlyMemory<byte>> frames, ImageSize size)
    {
        if (index.Length != frames.Length * IndexEntryLength)
        {
            return false;
        }

        var expectedOffset = sizeof(uint);
        foreach (var frame in frames)
        {
            var frameOffset = BinaryPrimitives.ReadInt32LittleEndian(index[IndexOffsetField..]);
            var frameSize = BinaryPrimitives.ReadInt32LittleEndian(index[IndexSizeField..]);
            if (!index.StartsWith("00db"u8) || frameOffset != expectedOffset || frameSize != frame.Length)
            {
                return false;
            }

            var chunk = movi[frameOffset..];
            if (!chunk.StartsWith("00db"u8) || ReadChunkSize(chunk) != frameSize || !ValidatePixels(chunk.Slice(ChunkHeaderLength, frameSize), frame.Span, size))
            {
                return false;
            }

            expectedOffset += ChunkHeaderLength + frameSize;
            index = index[IndexEntryLength..];
        }

        return true;
    }

    /// <summary>Checks a stored bottom-up, unused-alpha BGR pixel raster.</summary>
    /// <param name="stored">The AVI payload.</param>
    /// <param name="pixels">The original top-down RGBA pixels.</param>
    /// <param name="size">The source dimensions.</param>
    /// <returns>Whether RGB matches and the unused fourth channel is zero.</returns>
    private static bool ValidatePixels(ReadOnlySpan<byte> stored, ReadOnlySpan<byte> pixels, ImageSize size)
    {
        var stride = size.Width * PixelLength;
        for (var y = 0; y < size.Height; y++)
        {
            var source = pixels.Slice(y * stride, stride);
            var destination = stored.Slice((size.Height - 1 - y) * stride, stride);
            if (!ValidateRow(destination, source))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks source and stored pixels in one row without relying on the encoder.</summary>
    /// <param name="stored">The stored BGRX bytes.</param>
    /// <param name="pixels">The source RGBA bytes.</param>
    /// <returns>Whether all converted pixels match.</returns>
    private static bool ValidateRow(ReadOnlySpan<byte> stored, ReadOnlySpan<byte> pixels)
    {
        const int blue = 2;
        const int unused = 3;
        for (var offset = 0; offset < pixels.Length; offset += PixelLength)
        {
            if (stored[offset] != pixels[offset + blue] || stored[offset + 1] != pixels[offset + 1]
                || stored[offset + blue] != pixels[offset] || stored[offset + unused] != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the next chunk after an even-sized RIFF chunk.</summary>
    /// <param name="chunk">The file from the current chunk boundary.</param>
    /// <returns>The file from the next chunk boundary.</returns>
    private static ReadOnlySpan<byte> MoveToNextChunk(ReadOnlySpan<byte> chunk) => chunk[(ChunkHeaderLength + ReadChunkSize(chunk))..];

    /// <summary>Reads a RIFF chunk's payload length.</summary>
    /// <param name="chunk">The chunk header and subsequent data.</param>
    /// <returns>The generated chunk's payload size.</returns>
    private static int ReadChunkSize(ReadOnlySpan<byte> chunk) => BinaryPrimitives.ReadInt32LittleEndian(chunk[sizeof(uint)..]);

    /// <summary>A generated video's dimensions and duration in frames.</summary>
    /// <param name="Size">The common frame dimensions.</param>
    /// <param name="Count">The frame count.</param>
    private readonly record struct ClipShape(ImageSize Size, int Count);

    /// <summary>A generated video with packed RGBA frames.</summary>
    /// <param name="Shape">The frame dimensions and count.</param>
    /// <param name="Pixels">The contiguous packed RGBA frames.</param>
    private sealed record Clip(ClipShape Shape, byte[] Pixels);
}
