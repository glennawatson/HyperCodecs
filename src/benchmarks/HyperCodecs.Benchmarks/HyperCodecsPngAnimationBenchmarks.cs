// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Validates and composites generated APNG frames into reused canvas storage.</summary>
public class HyperCodecsPngAnimationBenchmarks
{
    /// <summary>The dimension of a small animated image.</summary>
    private const int Small = 64;

    /// <summary>The dimension of the larger animated image.</summary>
    private const int Large = 512;

    /// <summary>The number of generated frames.</summary>
    private const int FrameCount = 2;

    /// <summary>The generated image with full-frame mixed-alpha OVER.</summary>
    private ReadOnlyMemory<byte> _image;

    /// <summary>The canvas reused across operations.</summary>
    private byte[] _canvas = [];

    /// <summary>Gets or sets the width and height of the animation.</summary>
    [Params(Small, Large)]
    public int Dimension { get; set; }

    /// <summary>Builds standard fdAT chunks out of freshly encoded PNG IDAT streams.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 35_353;
        var cancellationToken = CancellationToken.None;
        var size = new ImageSize(Dimension, Dimension);
        _canvas = new byte[size.RedGreenBlueAlphaByteCount];
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        random.NextBytes(pixels);
        var still = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(pixels, size, still, cancellationToken);
        var writer = new ArrayBufferWriter<byte>();
        var firstChunk = PngImage.SignatureLength;
        _ = PngImage.ReadHeader(still.WrittenSpan, ref firstChunk, cancellationToken);
        writer.Write(still.WrittenSpan[..firstChunk]);
        WriteAnimationControl(writer, cancellationToken);
        WriteFrameControl(writer, size, 0, PngFrameControl.Source, cancellationToken);
        WriteDefault(writer, still.WrittenSpan, firstChunk, cancellationToken);

        random.NextBytes(pixels);
        still.ResetWrittenCount();
        PngEncoder.Encode(pixels, size, still, cancellationToken);
        WriteFrameControl(writer, size, 1, PngFrameControl.Over, cancellationToken);
        WriteFrameData(writer, still.WrittenSpan, firstChunk, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.End, [], cancellationToken);
        _image = writer.WrittenMemory;
    }

    /// <summary>Validates the frame sequence and returns its count.</summary>
    /// <returns>The number of animation frames.</returns>
    [Benchmark]
    public int GetFrameCount() => PngAnimation.GetFrameCount(_image.Span, CancellationToken.None);

    /// <summary>Validates the animation and reads the final display delay.</summary>
    /// <returns>The encoded display delay.</returns>
    [Benchmark]
    public TimeSpan GetFrameDelay() => ImageFrames.GetDelay(_image.Span, FrameCount - 1, CancellationToken.None);

    /// <summary>Decodes the full-canvas SOURCE frame directly into the caller's buffer.</summary>
    /// <returns>The first rendered byte.</returns>
    [Benchmark]
    public byte DecodeFirstFrame()
    {
        _ = PngAnimation.DecodeFrame(_image, 0, _canvas, CancellationToken.None);
        return _canvas[0];
    }

    /// <summary>Decodes two zlib streams and blends the second frame over the first.</summary>
    /// <returns>The first rendered byte.</returns>
    [Benchmark]
    public byte DecodeLastFrame()
    {
        _ = PngAnimation.DecodeFrame(_image, FrameCount - 1, _canvas, CancellationToken.None);
        return _canvas[0];
    }

    /// <summary>Declares the two-frame animation.</summary>
    /// <param name="writer">The APNG writer.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    private static void WriteAnimationControl(ArrayBufferWriter<byte> writer, CancellationToken cancellationToken)
    {
        Span<byte> control = stackalloc byte[sizeof(ulong)];
        control.Clear();
        BinaryPrimitives.WriteInt32BigEndian(control, FrameCount);
        PngEncodedChunk.Write(writer, PngAnimationReader.AnimationControl, control, cancellationToken);
    }

    /// <summary>Writes a full-canvas fcTL with no disposal.</summary>
    /// <param name="writer">The APNG writer.</param>
    /// <param name="size">The canvas size in pixels.</param>
    /// <param name="sequence">The frame control's sequence number.</param>
    /// <param name="blend">The frame's blend operation.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    private static void WriteFrameControl(ArrayBufferWriter<byte> writer, ImageSize size, uint sequence, byte blend, CancellationToken cancellationToken)
    {
        const int PayloadBytes = 26;
        Span<byte> detail = stackalloc byte[PayloadBytes];
        detail.Clear();
        BinaryPrimitives.WriteUInt32BigEndian(detail, sequence);
        BinaryPrimitives.WriteInt32BigEndian(detail[sizeof(uint)..], size.Width);
        BinaryPrimitives.WriteInt32BigEndian(detail[sizeof(ulong)..], size.Height);
        detail[^1] = blend;
        PngEncodedChunk.Write(writer, PngAnimationReader.FrameControl, detail, cancellationToken);
    }

    /// <summary>Copies the first PNG's existing IDAT chunks without its trailer.</summary>
    /// <param name="writer">The APNG writer.</param>
    /// <param name="source">The complete default PNG.</param>
    /// <param name="start">The first chunk after IHDR.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    private static void WriteDefault(ArrayBufferWriter<byte> writer, ReadOnlySpan<byte> source, int start, CancellationToken cancellationToken)
    {
        var position = start;
        var chunk = PngChunk.Read(source, ref position, cancellationToken);
        while (chunk.Type == PngChunk.ImageData)
        {
            var end = position;
            chunk = PngChunk.Read(source, ref position, cancellationToken);
            if (chunk.Type != PngChunk.End)
            {
                continue;
            }

            writer.Write(source[start..end]);
            return;
        }
    }

    /// <summary>Converts the second PNG's IDAT payloads into sequenced fdAT chunks.</summary>
    /// <param name="writer">The APNG writer.</param>
    /// <param name="source">The complete PNG of the second frame.</param>
    /// <param name="position">The first chunk after IHDR.</param>
    /// <param name="cancellationToken">Cancels reading and writing chunks.</param>
    private static void WriteFrameData(ArrayBufferWriter<byte> writer, ReadOnlySpan<byte> source, int position, CancellationToken cancellationToken)
    {
        var sequence = (uint)FrameCount;
        var chunk = PngChunk.Read(source, ref position, cancellationToken);
        while (chunk.Type == PngChunk.ImageData)
        {
            var data = new byte[sizeof(uint) + chunk.Length];
            BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
            chunk.Data(source).CopyTo(data.AsSpan(sizeof(uint)));
            PngEncodedChunk.Write(writer, PngAnimationReader.FrameData, data, cancellationToken);
            sequence++;
            chunk = PngChunk.Read(source, ref position, cancellationToken);
        }
    }
}
