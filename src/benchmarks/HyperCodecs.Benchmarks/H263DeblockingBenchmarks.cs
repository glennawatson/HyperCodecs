// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures motion and in-loop deblocking for a two-picture H.263 group.</summary>
public class H263DeblockingBenchmarks
{
    /// <summary>The QCIF luma width.</summary>
    private const int Width = 176;

    /// <summary>The QCIF luma height.</summary>
    private const int Height = 144;

    /// <summary>The quantizer used to encode the reference and predicted pictures.</summary>
    private const int Quantizer = 13;

    /// <summary>The source of the independent reference picture.</summary>
    private readonly VideoFrame _initial = new(Width, Height, 0);

    /// <summary>The source of the dependent picture.</summary>
    private readonly VideoFrame _moving = new(Width, Height, 0);

    /// <summary>The reused picture output.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The packet containing the independent reference picture.</summary>
    private readonly MediaPacket _intraPacket = new();

    /// <summary>The packet containing the dependent picture.</summary>
    private readonly MediaPacket _interPacket = new();

    /// <summary>The decoder output list, reused across calls.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The encoder retaining its reusable reconstruction surfaces.</summary>
    private H263Encoder? _encoder;

    /// <summary>The decoder retaining its warmed reference and display buffers.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets whether the picture uses overlap as well as deblocking.</summary>
    [Params(false, true)]
    public bool Overlap { get; set; }

    /// <summary>Prepares the reference and dependent pictures and warms the codec buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int MotionStep = 3;
        var options = new H263EncoderOptions(H263MotionMode.ExtendedBounded, default, default, true, H263IntraPrediction.Disabled)
        {
            UseDeblockingFilter = true,
            AdvancedPrediction = Overlap ? H263AdvancedPredictionMode.BlockVectors : H263AdvancedPredictionMode.Disabled,
        };
        _encoder = H263Encoder.Create(Width, Height, Quantizer, options);
        FillFrame(_initial, 0);
        FillFrame(_moving, MotionStep);
        _ = EncodePair();
        _encoded.ResetWrittenCount();
        _ = _encoder.Encode(_initial, true, _encoded, CancellationToken.None);
        _encoded.WrittenSpan.CopyTo(_intraPacket.Begin(0, _encoded.WrittenCount, 0, 1, true));
        _encoded.ResetWrittenCount();
        _ = _encoder.Encode(_moving, false, _encoded, CancellationToken.None);
        _encoded.WrittenSpan.CopyTo(_interPacket.Begin(0, _encoded.WrittenCount, 1, 1, false));
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default));
        DecodePair();
    }

    /// <summary>Releases the decoder and its retained buffers.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes a filtered intra reference and its motion-compensated dependent picture.</summary>
    /// <returns>The combined packet size.</returns>
    [Benchmark]
    public int EncodePair()
    {
        var encoder = Required.Value(_encoder);
        _encoded.ResetWrittenCount();
        _ = encoder.Encode(_initial, true, _encoded, CancellationToken.None);
        _ = encoder.Encode(_moving, false, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Decodes and filters both pictures with the same initial state on each invocation.</summary>
    [Benchmark]
    public void DecodePair()
    {
        var decoder = Required.Value(_decoder);
        DecodeAndRecycle(decoder, _intraPacket);
        DecodeAndRecycle(decoder, _interPacket);
    }

    /// <summary>Fills all three planes with motion and edges small enough to exercise the filter.</summary>
    /// <param name="picture">The frame being filled.</param>
    /// <param name="phase">The horizontal displacement in luma samples.</param>
    private static void FillFrame(VideoFrame picture, int phase)
    {
        FillPlane(picture.Y, picture.Width, phase);
        FillPlane(picture.U, picture.ChromaWidth, phase >> 1);
        FillPlane(picture.V, picture.ChromaWidth, -(phase >> 1));
    }

    /// <summary>Fills a plane with a smoothly varying signal and local steps.</summary>
    /// <param name="plane">The plane being filled.</param>
    /// <param name="stride">The samples per row.</param>
    /// <param name="phase">The horizontal displacement.</param>
    private static void FillPlane(Span<byte> plane, int stride, int phase)
    {
        const int BlockShift = 3;
        const int TextureMask = 0x1F;
        const int RowSlope = 7;
        const int ColumnSlope = 11;
        const int BaseSample = 96;
        for (var row = 0; row < plane.Length / stride; row++)
        {
            var shift = ((row >> BlockShift) & 1) == 0 ? phase : -phase;
            for (var column = 0; column < stride; column++)
            {
                var shifted = column + shift;
                var texture = ((row * RowSlope) + (shifted * ColumnSlope)) & TextureMask;
                plane[(row * stride) + column] = (byte)(BaseSample + texture + (shifted >> BlockShift));
            }
        }
    }

    /// <summary>Decodes one picture and returns its display buffer to the decoder.</summary>
    /// <param name="decoder">The decoder and its current reference.</param>
    /// <param name="packet">The next coded packet.</param>
    private void DecodeAndRecycle(VideoDecoder decoder, MediaPacket packet)
    {
        decoder.Decode(packet, _decoded);
        decoder.Recycle(_decoded[0]);
        _decoded.Clear();
    }
}
