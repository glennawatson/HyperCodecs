// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures coding and reconstruction of Annex K slices.</summary>
public class H263SliceBenchmarks
{
    /// <summary>The QCIF luma width.</summary>
    private const int Width = 176;

    /// <summary>The QCIF luma height.</summary>
    private const int Height = 144;

    /// <summary>The fixed luma and chroma quantizer.</summary>
    private const int Quantizer = 5;

    /// <summary>The textured input for the transform workload.</summary>
    private readonly VideoFrame _source = new(Width, Height, 0);

    /// <summary>The flat input that exactly matches its reconstructed reference.</summary>
    private readonly VideoFrame _flat = new(Width, Height, 0);

    /// <summary>The reused destination for coded picture bytes.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The intra packet decoded by the benchmark.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>The reused list for output pictures.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The encoder for textured pictures.</summary>
    private H263Encoder? _encoder;

    /// <summary>The encoder that retains the flat reference.</summary>
    private H263Encoder? _skipEncoder;

    /// <summary>The decoder retaining its picture and prediction buffers.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets whether the picture uses reverse-order rectangles instead of sequential free-running slices.</summary>
    [Params(false, true)]
    public bool RectangularSlices { get; set; }

    /// <summary>Creates both workloads and warms their reusable buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int RectangleSliceArea = 12;
        const int RectangleSliceColumns = 4;
        const int RunningSliceArea = 7;
        const byte NeutralSample = 128;
        var slices = RectangularSlices ? new H263SliceOptions(RectangleSliceArea, RectangleSliceColumns, true) : new(RunningSliceArea, 0, false);
        var options = new H263EncoderOptions(H263MotionMode.ExtendedBounded, default, default, false, H263IntraPrediction.FromAbove) { Slices = slices };
        _encoder = H263Encoder.Create(Width, Height, Quantizer, options);
        _skipEncoder = H263Encoder.Create(Width, Height, Quantizer, options);
        Fill(_source.Y, Width);
        Fill(_source.U, _source.ChromaWidth);
        Fill(_source.V, _source.ChromaWidth);
        _flat.Y.AsSpan().Fill(NeutralSample);
        _flat.U.AsSpan().Fill(NeutralSample);
        _flat.V.AsSpan().Fill(NeutralSample);
        _ = _skipEncoder.Encode(_flat, false, _encoded, CancellationToken.None);
        _ = EncodeSkippedPicture();
        _ = EncodeIntraPicture();
        _encoded.WrittenSpan.CopyTo(_packet.Begin(0, _encoded.WrittenCount, 0, 1, true));
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default));
        DecodeIntraPicture();
    }

    /// <summary>Releases the decoder's reusable picture buffers.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes a textured independent picture with coefficient prediction within each slice.</summary>
    /// <returns>The coded picture size.</returns>
    [Benchmark]
    public int EncodeIntraPicture()
    {
        _encoded.ResetWrittenCount();
        _ = Required.Value(_encoder).Encode(_source, true, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Writes slice headers and skip flags for a picture that exactly matches its reference.</summary>
    /// <returns>The coded picture size.</returns>
    [Benchmark]
    public int EncodeSkippedPicture()
    {
        _encoded.ResetWrittenCount();
        _ = Required.Value(_skipEncoder).Encode(_flat, false, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Reconstructs the intra slices and recycles the finished picture.</summary>
    [Benchmark]
    public void DecodeIntraPicture()
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(_packet, _decoded);
        decoder.Recycle(_decoded[0]);
        _decoded.Clear();
    }

    /// <summary>Fills a plane with structure across both dimensions and transform boundaries.</summary>
    /// <param name="samples">The plane to fill.</param>
    /// <param name="stride">The number of samples in a row.</param>
    private static void Fill(Span<byte> samples, int stride)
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
