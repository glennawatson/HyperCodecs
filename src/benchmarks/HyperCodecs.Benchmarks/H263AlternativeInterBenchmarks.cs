// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Annex S on QCIF predicted pictures containing dense luma and simpler chroma blocks.</summary>
public class H263AlternativeInterBenchmarks
{
    /// <summary>The QCIF luma width.</summary>
    private const int Width = 176;

    /// <summary>The QCIF luma height.</summary>
    private const int Height = 144;

    /// <summary>The picture quantizer.</summary>
    private const int Quantizer = 5;

    /// <summary>The number of coded pictures for one forward and reverse change.</summary>
    private const int PicturesPerPair = 2;

    /// <summary>The sample at the centre of the eight-bit range.</summary>
    private const byte NeutralSample = 128;

    /// <summary>The flat phase of the encoding workload.</summary>
    private readonly VideoFrame _flat = new(Width, Height, 0);

    /// <summary>The patterned phase of the encoding workload.</summary>
    private readonly VideoFrame _patterned = new(Width, Height, 0);

    /// <summary>The destination reused for every encode.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The frame list for the decoder output.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The predicted packet introducing the pattern.</summary>
    private readonly MediaPacket _addPattern = new();

    /// <summary>The predicted packet removing the pattern.</summary>
    private readonly MediaPacket _removePattern = new();

    /// <summary>The encoder with Annex S enabled.</summary>
    private readonly H263Encoder _encoder = H263Encoder.Create(
        Width,
        Height,
        Quantizer,
        new(H263MotionMode.ExtendedBounded, default, default, false, H263IntraPrediction.Disabled) { UseAlternativeInterCodes = true });

    /// <summary>The decoder retaining the reconstructed reference.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Creates an independent reference and two predicted packets, then warms the codec buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const byte PatternedBlueSample = 136;
        const byte PatternedRedSample = 120;
        _flat.Y.AsSpan().Fill(NeutralSample);
        _flat.U.AsSpan().Fill(NeutralSample);
        _flat.V.AsSpan().Fill(NeutralSample);
        _patterned.Y.AsSpan().Fill(NeutralSample);
        _patterned.U.AsSpan().Fill(PatternedBlueSample);
        _patterned.V.AsSpan().Fill(PatternedRedSample);
        FillPattern();
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default));
        _ = _encoder.Encode(_flat, false, _encoded, CancellationToken.None);
        var reference = new MediaPacket();
        _encoded.WrittenSpan.CopyTo(reference.Begin(0, _encoded.WrittenCount, 0, 1, true));
        DecodeAndRecycle(reference);
        _ = Encode(_patterned);
        _encoded.WrittenSpan.CopyTo(_addPattern.Begin(0, _encoded.WrittenCount, 1, 1, false));
        _ = Encode(_flat);
        _encoded.WrittenSpan.CopyTo(_removePattern.Begin(0, _encoded.WrittenCount, PicturesPerPair, 1, false));
        DecodePair();
    }

    /// <summary>Releases the decoder's picture buffers.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes two changes to a reconstructed picture.</summary>
    /// <returns>The total number of bytes in the two predicted packets.</returns>
    [Benchmark(OperationsPerInvoke = PicturesPerPair)]
    public int EncodePair() => Encode(_patterned) + Encode(_flat);

    /// <summary>Decodes the two alternating predicted packets.</summary>
    [Benchmark(OperationsPerInvoke = PicturesPerPair)]
    public void DecodePair()
    {
        DecodeAndRecycle(_addPattern);
        DecodeAndRecycle(_removePattern);
    }

    /// <summary>Fills the first luma block of each macroblock with wide residual levels in zigzag order.</summary>
    private void FillPattern()
    {
        const int BlockSide = JpegDiscreteCosineTransformOrder.Side;
        const int LumaDenseCoefficient = 195;
        const int LumaFinalCoefficient = 105;
        const double ConstantWeight = 0.7071067811865476D;
        const double SampleCenter = 0.5D;
        const int SecondFrequency = 2;
        const int TransformScale = 4;
        for (var row = 0; row < BlockSide; row++)
        {
            for (var column = 0; column < BlockSide; column++)
            {
                var horizontal = Math.Cos((column + SampleCenter) * Math.PI / BlockSide);
                var verticalAngle = (row + SampleCenter) * Math.PI / BlockSide;
                var vertical = Math.Cos(verticalAngle);
                var verticalSecond = Math.Cos(SecondFrequency * verticalAngle);
                var residual = ((LumaDenseCoefficient * (ConstantWeight - horizontal + vertical)) + (LumaFinalCoefficient * verticalSecond)) * ConstantWeight / TransformScale;
                var sample = (byte)Math.Round(NeutralSample + residual);
                FillMacroblocks(row, column, sample);
            }
        }
    }

    /// <summary>Copies a single sample of the dense block to its position in every macroblock.</summary>
    /// <param name="row">The sample row within the block.</param>
    /// <param name="column">The sample column within the block.</param>
    /// <param name="sample">The computed luma value.</param>
    private void FillMacroblocks(int row, int column, byte sample)
    {
        for (var y = row; y < Height; y += H263Format.MacroblockSide)
        {
            for (var x = column; x < Width; x += H263Format.MacroblockSide)
            {
                _patterned.Y[(y * Width) + x] = sample;
            }
        }
    }

    /// <summary>Encodes a predicted picture into the reused buffer.</summary>
    /// <param name="picture">The source.</param>
    /// <returns>The coded size.</returns>
    private int Encode(VideoFrame picture)
    {
        _encoded.ResetWrittenCount();
        _ = _encoder.Encode(picture, false, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Decodes the packet and returns the displayed frame to the decoder.</summary>
    /// <param name="packet">The selected picture.</param>
    private void DecodeAndRecycle(MediaPacket packet)
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(packet, _decoded);
        decoder.Recycle(_decoded[0]);
        _decoded.Clear();
    }
}
