// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Annex F motion search, prediction and residual reconstruction in a two-picture group.</summary>
public class H263AdvancedPredictionBenchmarks
{
    /// <summary>The QCIF picture width.</summary>
    private const int Width = 176;

    /// <summary>The QCIF picture height.</summary>
    private const int Height = 144;

    /// <summary>The encoder's starting quantizer.</summary>
    private const int Quantizer = 5;

    /// <summary>The source of the initial reference picture.</summary>
    private readonly VideoFrame _reference = new(Width, Height, 0);

    /// <summary>The source of the overlapped predicted picture.</summary>
    private readonly VideoFrame _moving = new(Width, Height, 0);

    /// <summary>The reused picture output.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The initial reference packet.</summary>
    private readonly MediaPacket _referencePacket = new();

    /// <summary>The following Annex F packet.</summary>
    private readonly MediaPacket _predictedPacket = new();

    /// <summary>The reusable decoded picture list.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The encoder retaining its reusable surfaces.</summary>
    private H263Encoder? _encoder;

    /// <summary>The decoder retaining the previous picture and reusable display storage.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets whether to search whole macroblocks or individual luma blocks.</summary>
    [Params(H263AdvancedPredictionMode.MacroblockVectors, H263AdvancedPredictionMode.BlockVectors)]
    public H263AdvancedPredictionMode PredictionMode { get; set; }

    /// <summary>Creates the input and warms the encoder, decoder and output buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int MotionPhase = 3;
        var options = new H263EncoderOptions(H263MotionMode.ExtendedBounded, default, default, false, H263IntraPrediction.Disabled) { AdvancedPrediction = PredictionMode };
        _encoder = H263Encoder.Create(Width, Height, Quantizer, options);
        FillFrame(_reference, 0);
        FillFrame(_moving, MotionPhase);
        _ = EncodePair();
        _encoded.ResetWrittenCount();
        _ = _encoder.Encode(_reference, true, _encoded, CancellationToken.None);
        _encoded.WrittenSpan.CopyTo(_referencePacket.Begin(0, _encoded.WrittenCount, 0, 1, true));
        _encoded.ResetWrittenCount();
        _ = _encoder.Encode(_moving, false, _encoded, CancellationToken.None);
        _encoded.WrittenSpan.CopyTo(_predictedPacket.Begin(0, _encoded.WrittenCount, 1, 1, false));
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default));
        DecodePair();
    }

    /// <summary>Releases the decoder and its retained buffers.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes a reference and the textured Annex F picture predicted from it.</summary>
    /// <returns>The size in bytes of the two coded pictures.</returns>
    [Benchmark]
    public int EncodePair()
    {
        var encoder = Required.Value(_encoder);
        _encoded.ResetWrittenCount();
        _ = encoder.Encode(_reference, true, _encoded, CancellationToken.None);
        _ = encoder.Encode(_moving, false, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Restores the reference before decoding the same overlapping predictions on every invocation.</summary>
    [Benchmark]
    public void DecodePair()
    {
        var decoder = Required.Value(_decoder);
        DecodeAndRecycle(decoder, _referencePacket);
        DecodeAndRecycle(decoder, _predictedPacket);
    }

    /// <summary>Fills all three planes with moving luma detail and chroma variation.</summary>
    /// <param name="frame">The picture to fill.</param>
    /// <param name="phase">The motion step of this picture.</param>
    private static void FillFrame(VideoFrame frame, int phase)
    {
        FillPlane(frame.Y, frame.Width, phase);
        FillPlane(frame.U, frame.ChromaWidth, phase >> 1);
        FillPlane(frame.V, frame.ChromaWidth, -(phase >> 1));
    }

    /// <summary>Fills a textured plane with distinct displacements on successive block rows.</summary>
    /// <param name="samples">The plane to fill.</param>
    /// <param name="stride">The number of samples per row.</param>
    /// <param name="phase">The horizontal displacement step.</param>
    private static void FillPlane(Span<byte> samples, int stride, int phase)
    {
        const int BlockShift = 3;
        const int RowVariation = 7;
        const int ColumnVariation = 13;
        const int StripeWidth = 17;
        for (var row = 0; row < samples.Length / stride; row++)
        {
            var shift = ((row >> BlockShift) & 1) == 0 ? phase : -phase;
            for (var column = 0; column < stride; column++)
            {
                samples[(row * stride) + column] = unchecked((byte)((row * RowVariation) + (((column + shift) % StripeWidth) * ColumnVariation)));
            }
        }
    }

    /// <summary>Decodes a packet and returns its display allocation to the decoder.</summary>
    /// <param name="decoder">The warmed decoder.</param>
    /// <param name="packet">The next picture in the group.</param>
    private void DecodeAndRecycle(VideoDecoder decoder, MediaPacket packet)
    {
        decoder.Decode(packet, _decoded);
        decoder.Recycle(_decoded[0]);
        _decoded.Clear();
    }
}
