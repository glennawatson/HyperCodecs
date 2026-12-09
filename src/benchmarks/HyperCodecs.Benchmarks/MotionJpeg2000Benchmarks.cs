// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Motion JPEG 2000 packaging and reconstruction of ten-bit 4:2:0 video.</summary>
public class MotionJpeg2000Benchmarks
{
    /// <summary>The visible luma width.</summary>
    private const int Width = 321;

    /// <summary>The visible luma height.</summary>
    private const int Height = 241;

    /// <summary>The number of fields in an interlaced picture.</summary>
    private const int FieldCount = 2;

    /// <summary>The number of bits per source component sample.</summary>
    private const int Precision = 10;

    /// <summary>The chroma spacing along both axes.</summary>
    private const int Sampling = 2;

    /// <summary>The first compressed field or progressive picture.</summary>
    private readonly ArrayBufferWriter<byte> _first = new();

    /// <summary>The second compressed field, when interlaced.</summary>
    private readonly ArrayBufferWriter<byte> _second = new();

    /// <summary>The reusable output for sample packaging.</summary>
    private readonly ArrayBufferWriter<byte> _sample = new();

    /// <summary>The packet used for all repeated decode operations.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>The reusable output collection.</summary>
    private readonly List<VideoFrame> _frames = [with(1)];

    /// <summary>The decoder under test.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets whether the sample contains two field codestreams.</summary>
    [Params(false, true)]
    public bool Interlaced { get; set; }

    /// <summary>Generates the compressed source, builds an MJ2 sample and warms the decoder.</summary>
    [GlobalSetup]
    public void Setup()
    {
        ReadOnlyMemory<byte> configuration = default;
        if (Interlaced)
        {
            const byte FieldBoxBytes = 10;
            configuration = new byte[] { 0, 0, 0, FieldBoxBytes, (byte)'f', (byte)'i', (byte)'e', (byte)'l', FieldCount, 1 };
            Encode(_first, (Height + 1) / FieldCount);
            Encode(_second, Height / FieldCount);
        }
        else
        {
            Encode(_first, Height);
        }

        _ = Write();
        _sample.WrittenSpan.CopyTo(_packet.Begin(0, _sample.WrittenCount, 0, 0, true));
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg2000, 0, 0, 0, Width, Height, configuration));
        _ = Decode();
    }

    /// <summary>Writes the codestream boxes into the reusable packet writer.</summary>
    /// <returns>The complete sample size.</returns>
    [Benchmark]
    public int Write()
    {
        _sample.ResetWrittenCount();
        MotionJpeg2000.WriteSample(_first.WrittenSpan, _second.WrittenSpan, _sample, CancellationToken.None);
        return _sample.WrittenCount;
    }

    /// <summary>Decodes one picture into recyclable native video planes.</summary>
    /// <returns>The number of reconstructed samples.</returns>
    [Benchmark]
    public int Decode()
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(_packet, _frames);
        var frame = _frames[0];
        _frames.Clear();
        decoder.Recycle(frame);
        return frame.Y16.Length + frame.U16.Length + frame.V16.Length;
    }

    /// <summary>Releases the decoder after measurement.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Builds one packed codestream using deterministic native component samples.</summary>
    /// <param name="output">The destination for JPEG 2000.</param>
    /// <param name="height">The visible height of the progressive picture or field.</param>
    private static void Encode(ArrayBufferWriter<byte> output, int height)
    {
        const int Levels = 2;
        const int Modulo = 1 << Precision;
        var size = new ImageSize(Width, height);
        var chroma = new ImageSize((Width + 1) / Sampling, (height + 1) / Sampling);
        var lumaCount = Width * height;
        var chromaCount = chroma.Width * chroma.Height;
        var samples = new int[lumaCount + chromaCount + chromaCount];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = ((index * Width) + height) % Modulo;
        }

        var depth = new Jpeg2000SamplePrecision(Precision, false);
        ReadOnlySpan<Jpeg2000ComponentPlane> planes =
        [
            new(size, 0, 0, 0, 1, 1, depth),
            new(chroma, lumaCount, 0, 0, Sampling, Sampling, depth),
            new(chroma, lumaCount + chromaCount, 0, 0, Sampling, Sampling, depth),
        ];
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, Jpeg2000EncodingOptions.Default with { DecompositionLevels = Levels }, output, CancellationToken.None);
    }
}
