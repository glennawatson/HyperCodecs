// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Annex P prediction with reused reference and output pictures.</summary>
public class H263ReferenceResamplingBenchmarks
{
    /// <summary>The standard CIF picture width.</summary>
    private const int CifWidth = 352;

    /// <summary>The standard CIF picture height.</summary>
    private const int CifHeight = 288;

    /// <summary>The number of pictures in a complete enlargement and reduction cycle.</summary>
    private const int ResizeCyclePictures = 2;

    /// <summary>The format of the smaller picture.</summary>
    private static readonly H263Format CifFormat = H263Format.FromCustomSize(CifWidth, CifHeight);

    /// <summary>The format of the larger picture.</summary>
    private static readonly H263Format FourCifFormat = H263Format.FromCustomSize(CifWidth + CifWidth, CifHeight + CifHeight);

    /// <summary>An offset with different horizontal and vertical steps at each edge.</summary>
    private static readonly H263ReferenceWarp Warp = CreateWarp();

    /// <summary>The smaller reference and output picture.</summary>
    private readonly VideoFrame _cif = new(CifFormat.Width, CifFormat.Height, 0);

    /// <summary>The larger reference and output picture.</summary>
    private readonly VideoFrame _fourCif = new(FourCifFormat.Width, FourCifFormat.Height, 0);

    /// <summary>A separate destination for the same-size warp.</summary>
    private readonly VideoFrame _warped = new(FourCifFormat.Width, FourCifFormat.Height, 0);

    /// <summary>The unchanged sample values at the smaller encoded size.</summary>
    private readonly VideoFrame _smallInput = new(CifFormat.Width, CifFormat.Height, 0);

    /// <summary>The unchanged sample values at the larger encoded size.</summary>
    private readonly VideoFrame _largeInput = new(FourCifFormat.Width, FourCifFormat.Height, 0);

    /// <summary>The reused output writer for encoding resampled pictures.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The encoded picture that doubles both dimensions.</summary>
    private readonly MediaPacket _enlargement = new();

    /// <summary>The encoded picture that halves both dimensions.</summary>
    private readonly MediaPacket _reduction = new();

    /// <summary>The reused output queue for decoding.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The decoder retaining reference pictures between calls.</summary>
    private VideoDecoder? _decoder;

    /// <summary>The encoder with a completed reference at the smaller size.</summary>
    private H263Encoder? _encoder;

    /// <summary>Fills the references with repeatable, non-flat samples.</summary>
    [GlobalSetup]
    public void Setup()
    {
        PrepareSequence();
        const int Seed = 51;
        var random = new SeededRandom(Seed);
        random.NextBytes(_cif.Y);
        random.NextBytes(_cif.U);
        random.NextBytes(_cif.V);
        random.NextBytes(_fourCif.Y);
        random.NextBytes(_fourCif.U);
        random.NextBytes(_fourCif.V);
    }

    /// <summary>Releases the decoder and its private surfaces.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Resamples a CIF picture to twice its width and height.</summary>
    [Benchmark]
    public void EnlargeReference() =>
        H263ReferenceResampler.Resample(_cif, CifFormat, _fourCif, FourCifFormat, default, false, CancellationToken.None);

    /// <summary>Resamples a 4CIF picture to half its width and height.</summary>
    [Benchmark]
    public void ReduceReference() =>
        H263ReferenceResampler.Resample(_fourCif, FourCifFormat, _cif, CifFormat, default, false, CancellationToken.None);

    /// <summary>Applies a nonlinear warp with a constant color outside a 4CIF reference.</summary>
    [Benchmark]
    public void WarpReference() =>
        H263ReferenceResampler.Resample(_fourCif, FourCifFormat, _warped, FourCifFormat, Warp, true, CancellationToken.None);

    /// <summary>Decodes the two alternating picture sizes and recycles the displayed pictures.</summary>
    [Benchmark(OperationsPerInvoke = ResizeCyclePictures)]
    public void DecodeAlternatingSizes()
    {
        DecodeAndRecycle(_enlargement);
        DecodeAndRecycle(_reduction);
    }

    /// <summary>Encodes two alternating picture sizes with the same sample values.</summary>
    [Benchmark(OperationsPerInvoke = ResizeCyclePictures)]
    public void EncodeAlternatingSizes()
    {
        _encoded.ResetWrittenCount();
        Required.Value(_encoder).EncodeResampled(_largeInput, _encoded, CancellationToken.None);
        _encoded.ResetWrittenCount();
        _encoder.EncodeResampled(_smallInput, _encoded, CancellationToken.None);
    }

    /// <summary>Creates a warp with a fractional displacement in both axes.</summary>
    /// <returns>The warp offsets, precision, and fill color.</returns>
    private static H263ReferenceWarp CreateWarp()
    {
        const int Translation = 15;
        const int Across = 11;
        const int Down = 7;
        const int CrossTerm = 23;
        const byte BorderLuma = 90;
        const byte BorderBlueDifference = 142;
        const byte BorderRedDifference = 117;
        return new(
            new(Translation, -Translation),
            new(Across, Across),
            new(-Down, Down),
            new(-CrossTerm, CrossTerm),
            H263WarpPrecision.SixteenthPixel,
            H263WarpFill.Color,
            new(BorderLuma, BorderBlueDifference, BorderRedDifference));
    }

    /// <summary>Fills a picture with the same sample value in all planes.</summary>
    /// <param name="frame">The picture to fill.</param>
    private static void FillFlatPicture(VideoFrame frame)
    {
        const byte Sample = 96;
        frame.Y.AsSpan().Fill(Sample);
        frame.U.AsSpan().Fill(Sample);
        frame.V.AsSpan().Fill(Sample);
    }

    /// <summary>Codes a three-picture sequence and warms both decoded output sizes.</summary>
    private void PrepareSequence()
    {
        const int Quantizer = 5;
        var encoder = new H263Encoder(CifWidth, CifHeight, Quantizer, H263MotionMode.ExtendedBounded);
        FillFlatPicture(_smallInput);
        FillFlatPicture(_largeInput);
        _ = encoder.Encode(_smallInput, false, _encoded, CancellationToken.None);
        var initial = new MediaPacket();
        _encoded.WrittenSpan.CopyTo(initial.Begin(0, _encoded.WrittenCount, 0, 1, true));
        _encoded.ResetWrittenCount();
        encoder.EncodeResampled(_largeInput, _encoded, CancellationToken.None);
        _encoded.WrittenSpan.CopyTo(_enlargement.Begin(0, _encoded.WrittenCount, 1, 1, false));
        _encoded.ResetWrittenCount();
        encoder.EncodeResampled(_smallInput, _encoded, CancellationToken.None);
        _encoded.WrittenSpan.CopyTo(_reduction.Begin(0, _encoded.WrittenCount, ResizeCyclePictures, 1, false));
        _encoder = encoder;
        PrepareDecodedPictures(initial);
    }

    /// <summary>Decodes one cycle to prepare the reused output frames.</summary>
    /// <param name="initial">The first picture.</param>
    private void PrepareDecodedPictures(MediaPacket initial)
    {
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, CifWidth, CifHeight, default));
        DecodeAndRecycle(initial);
        DecodeAlternatingSizes();
    }

    /// <summary>Decodes one packet and hands its visible frame back to the decoder.</summary>
    /// <param name="packet">The coded picture.</param>
    private void DecodeAndRecycle(MediaPacket packet)
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(packet, _decoded);
        decoder.Recycle(_decoded[0]);
        _decoded.Clear();
    }
}
