// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures motion encoding and reconstruction with partial edge macroblocks.</summary>
public class H263CustomPictureBenchmarks
{
    /// <summary>The smaller custom video width.</summary>
    private const int SmallWidth = 188;

    /// <summary>The smaller custom video height.</summary>
    private const int SmallHeight = 132;

    /// <summary>The larger custom video width.</summary>
    private const int LargeWidth = 708;

    /// <summary>The larger custom video height.</summary>
    private const int LargeHeight = 564;

    /// <summary>The benchmark quantizer.</summary>
    private const int Quantizer = 5;

    /// <summary>The reusable buffer for complete coded pictures.</summary>
    private readonly ArrayBufferWriter<byte> _bytes = new();

    /// <summary>The output queue, kept at one decoded picture.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The predicted packet containing edge and interior macroblocks.</summary>
    private readonly MediaPacket _prediction = new();

    /// <summary>The source picture without motion.</summary>
    private VideoFrame? _original;

    /// <summary>The source picture shifted by half a pixel.</summary>
    private VideoFrame? _shifted;

    /// <summary>The identical picture used to measure the visible-only skip check.</summary>
    private VideoFrame? _flat;

    /// <summary>The encoder with its padded working pictures warmed.</summary>
    private H263Encoder? _encoder;

    /// <summary>The encoder whose next input already matches its visible reference.</summary>
    private H263Encoder? _skipEncoder;

    /// <summary>The decoder with its padded reference and output surfaces warmed.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Whether the next encoded picture has the offset applied.</summary>
    private bool _encodeShifted;

    /// <summary>Gets or sets the visible picture height.</summary>
    [Params(SmallHeight, LargeHeight)]
    public int Height { get; set; }

    /// <summary>Prepares the inputs, coded packets and reusable working buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var width = Height == SmallHeight ? SmallWidth : LargeWidth;
        _original = CreatePicture(width, Height);
        _shifted = CreateShiftedPicture(_original);
        _encoder = new(width, Height, Quantizer, H263MotionMode.ExtendedLimited);
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, width, Height, default);
        _decoder = VideoDecoders.Create(track);
        _bytes.ResetWrittenCount();
        _ = _encoder.Encode(_original, forceIntraPicture: false, _bytes, CancellationToken.None);
        var intra = new MediaPacket();
        _bytes.WrittenSpan.CopyTo(intra.Begin(0, _bytes.WrittenCount, 0, 1, true));
        Required.Value(_decoder).Decode(intra, _decoded);
        _ = RecycleOutput();
        _ = EncodeMotion();
        _bytes.WrittenSpan.CopyTo(_prediction.Begin(0, _bytes.WrittenCount, 1, 1, false));
        _ = DecodePredicted();
        PrepareSkipEncoder(width);
    }

    /// <summary>Releases the warmed decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes motion in a custom picture and reuses the padded input and reference buffers.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeMotion()
    {
        _bytes.ResetWrittenCount();
        _encodeShifted = !_encodeShifted;
        _ = Required.Value(_encoder).Encode(_encodeShifted ? Required.Value(_shifted) : Required.Value(_original), forceIntraPicture: false, _bytes, CancellationToken.None);
        return _bytes.WrittenCount;
    }

    /// <summary>Writes an unchanged custom picture without filling its invisible padding again.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeSkipped()
    {
        _bytes.ResetWrittenCount();
        _ = Required.Value(_skipEncoder).Encode(Required.Value(_flat), forceIntraPicture: false, _bytes, CancellationToken.None);
        return _bytes.WrittenCount;
    }

    /// <summary>Reconstructs a custom predicted picture and crops its display samples.</summary>
    /// <returns>The reconstructed luma sample count.</returns>
    [Benchmark]
    public int DecodePredicted()
    {
        Required.Value(_decoder).Decode(_prediction, _decoded);
        return RecycleOutput();
    }

    /// <summary>Creates a gradient with discontinuities across the prediction grid.</summary>
    /// <param name="width">The visible picture width.</param>
    /// <param name="height">The visible picture height.</param>
    /// <returns>The source picture.</returns>
    private static VideoFrame CreatePicture(int width, int height)
    {
        const int HorizontalSlope = 5;
        const int VerticalSlope = 7;
        const byte BlueChroma = 99;
        const byte RedChroma = 143;
        var frame = new VideoFrame(width, height, 0);
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                frame.Y[(row * width) + column] = unchecked((byte)((column * HorizontalSlope) + (row * VerticalSlope)));
            }
        }

        frame.U.AsSpan().Fill(BlueChroma);
        frame.V.AsSpan().Fill(RedChroma);
        return frame;
    }

    /// <summary>Shifts a source image toward the left by half a pixel.</summary>
    /// <param name="original">The unshifted source picture.</param>
    /// <returns>The shifted picture.</returns>
    private static VideoFrame CreateShiftedPicture(VideoFrame original)
    {
        var width = original.Width;
        var shifted = new VideoFrame(width, original.Height, 0);
        original.U.AsSpan().CopyTo(shifted.U);
        original.V.AsSpan().CopyTo(shifted.V);
        for (var row = 0; row < original.Height; row++)
        {
            var start = row * width;
            for (var column = 0; column < width; column++)
            {
                var next = start + Math.Min(column + 1, width - 1);
                shifted.Y[start + column] = (byte)((original.Y[start + column] + original.Y[next] + 1) >> 1);
            }
        }

        return shifted;
    }

    /// <summary>Warms the skip path with an exactly reconstructible flat picture.</summary>
    /// <param name="width">The visible picture width.</param>
    private void PrepareSkipEncoder(int width)
    {
        const byte FlatSample = 96;
        _flat = new(width, Height, 0);
        _flat.Y.AsSpan().Fill(FlatSample);
        _flat.U.AsSpan().Fill(FlatSample);
        _flat.V.AsSpan().Fill(FlatSample);
        _skipEncoder = new(width, Height, Quantizer, H263MotionMode.ExtendedLimited);
        _ = _skipEncoder.Encode(_flat, forceIntraPicture: true, _bytes, CancellationToken.None);
        _ = EncodeSkipped();
    }

    /// <summary>Returns the visible picture to the decoder's reuse pool.</summary>
    /// <returns>The luma sample count.</returns>
    private int RecycleOutput()
    {
        var frame = _decoded[0];
        _decoded.Clear();
        Required.Value(_decoder).Recycle(frame);
        return frame.Y.Length;
    }
}
