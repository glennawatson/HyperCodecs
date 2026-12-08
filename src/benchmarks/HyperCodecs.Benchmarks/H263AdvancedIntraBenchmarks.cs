// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Annex I coding of a patterned picture.</summary>
public class H263AdvancedIntraBenchmarks
{
    /// <summary>The standard QCIF width.</summary>
    private const int Width = 176;

    /// <summary>The standard QCIF height.</summary>
    private const int Height = 144;

    /// <summary>The fixed luma and chroma quantizer.</summary>
    private const int PictureQuantizer = 5;

    /// <summary>The input with variation in both directions.</summary>
    private readonly VideoFrame _source = new(Width, Height, 0);

    /// <summary>The reused output buffer.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The encoded picture.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>The queue for the displayed picture.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The encoder with reusable picture and edge storage.</summary>
    private H263Encoder? _encoder;

    /// <summary>The decoder with reusable picture and edge storage.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets the coefficient predictor to measure.</summary>
    [Params(H263IntraPrediction.ConstantCoefficient, H263IntraPrediction.FromAbove, H263IntraPrediction.FromLeft)]
    public H263IntraPrediction PredictionMode { get; set; }

    /// <summary>Prepares the source and warms the reusable buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        FillPlane(_source.Y, Width);
        FillPlane(_source.U, _source.ChromaWidth);
        FillPlane(_source.V, _source.ChromaWidth);
        _encoder = H263Encoder.Create(Width, Height, PictureQuantizer, new(H263MotionMode.ExtendedBounded, default, default, false, PredictionMode));
        _ = EncodeIntraPicture();
        _encoded.WrittenSpan.CopyTo(_packet.Begin(0, _encoded.WrittenCount, 0, 1, true));
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default));
        DecodeIntraPicture();
    }

    /// <summary>Releases the decoder's surfaces.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes one independent Annex I picture.</summary>
    /// <returns>The encoded size in bytes.</returns>
    [Benchmark]
    public int EncodeIntraPicture()
    {
        _encoded.ResetWrittenCount();
        _ = Required.Value(_encoder).Encode(_source, true, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Decodes and recycles one independent Annex I picture.</summary>
    [Benchmark]
    public void DecodeIntraPicture()
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(_packet, _decoded);
        decoder.Recycle(_decoded[0]);
        _decoded.Clear();
    }

    /// <summary>Adds edges and gradients at different offsets in neighbouring blocks.</summary>
    /// <param name="samples">The plane to fill.</param>
    /// <param name="stride">The number of samples per row.</param>
    private static void FillPlane(Span<byte> samples, int stride)
    {
        const int RowVariation = 7;
        const int ColumnVariation = 13;
        const int StripeWidth = 17;
        for (var row = 0; row < samples.Length / stride; row++)
        {
            for (var column = 0; column < stride; column++)
            {
                samples[(row * stride) + column] = unchecked((byte)((row * RowVariation) + ((column % StripeWidth) * ColumnVariation)));
            }
        }
    }
}
