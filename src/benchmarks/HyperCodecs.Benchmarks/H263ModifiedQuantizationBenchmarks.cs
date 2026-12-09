// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures H.263 Annex T picture coding with mixed quantizers and large residuals.</summary>
public class H263ModifiedQuantizationBenchmarks
{
    /// <summary>The standard QCIF width.</summary>
    private const int Width = 176;

    /// <summary>The standard QCIF height.</summary>
    private const int Height = 144;

    /// <summary>The initial luma quantizer in the picture header.</summary>
    private const int PictureQuantizer = 8;

    /// <summary>The number of pictures decoded in the independent-predicted pair.</summary>
    private const int PicturesPerPair = 2;

    /// <summary>The per-macroblock quantizers used for alternating pictures.</summary>
    private readonly byte[] _quantizers = new byte[(Width / H263Format.MacroblockSide) * (Height / H263Format.MacroblockSide)];

    /// <summary>The reference input and the output used by every second encode.</summary>
    private readonly VideoFrame _light = new(Width, Height, 0);

    /// <summary>The input used by every other encode.</summary>
    private readonly VideoFrame _dark = new(Width, Height, 0);

    /// <summary>The reused destination for complete pictures.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The queue for a single displayed picture.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The independently coded packet.</summary>
    private readonly MediaPacket _intra = new();

    /// <summary>The predicted packet using modified quantization.</summary>
    private readonly MediaPacket _prediction = new();

    /// <summary>The encoder retaining its latest reconstruction.</summary>
    private readonly H263Encoder _encoder = new(Width, Height, PictureQuantizer, H263MotionMode.ExtendedBounded, default, default, useModifiedQuantization: true);

    /// <summary>The decoder retaining its reusable pictures.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Whether the next encoded picture is the darker frame.</summary>
    private bool _nextIsDark;

    /// <summary>Builds the test packets and warms the picture buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const byte LightSample = 224;
        const byte DarkSample = 32;
        FillPicture(_light, LightSample, DarkSample);
        FillPicture(_dark, DarkSample, LightSample);
        for (var macroblock = 0; macroblock < _quantizers.Length; macroblock++)
        {
            _quantizers[macroblock] = (byte)((macroblock % H263GroupHeader.MaximumQuantizer) + 1);
        }

        _ = _encoder.Encode(_light, false, _quantizers, _encoded, CancellationToken.None);
        _encoded.WrittenSpan.CopyTo(_intra.Begin(0, _encoded.WrittenCount, 0, 1, true));
        _nextIsDark = true;
        _ = EncodePrediction();
        _encoded.WrittenSpan.CopyTo(_prediction.Begin(0, _encoded.WrittenCount, 1, 1, false));
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default));
        DecodePair();
    }

    /// <summary>Releases the decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes one changed picture.</summary>
    /// <returns>The coded packet length.</returns>
    [Benchmark]
    public int EncodePrediction()
    {
        _encoded.ResetWrittenCount();
        _ = _encoder.Encode(_nextIsDark ? _dark : _light, false, _quantizers, _encoded, CancellationToken.None);
        _nextIsDark = !_nextIsDark;
        return _encoded.WrittenCount;
    }

    /// <summary>Decodes the independent reference and the predicted picture.</summary>
    [Benchmark(OperationsPerInvoke = PicturesPerPair)]
    public void DecodePair()
    {
        Required.Value(_decoder).Reset();
        DecodeAndRecycle(_intra);
        DecodeAndRecycle(_prediction);
    }

    /// <summary>Fills luma and chroma with opposite values to exercise both signs of the residual.</summary>
    /// <param name="picture">The input picture.</param>
    /// <param name="luma">The brightness of each luma sample.</param>
    /// <param name="chroma">The value of each chroma sample.</param>
    private static void FillPicture(VideoFrame picture, byte luma, byte chroma)
    {
        picture.Y.AsSpan().Fill(luma);
        picture.U.AsSpan().Fill(chroma);
        picture.V.AsSpan().Fill(chroma);
    }

    /// <summary>Returns one displayed picture to the decoder.</summary>
    /// <param name="packet">The coded picture.</param>
    private void DecodeAndRecycle(MediaPacket packet)
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(packet, _decoded);
        decoder.Recycle(_decoded[0]);
        _decoded.Clear();
    }
}
