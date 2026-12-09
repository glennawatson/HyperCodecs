// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures independent FITS framing, byte preview, scientific conversion, and writer paths.</summary>
public class FitsImageBenchmarks
{
    /// <summary>The width of a compact plane.</summary>
    private const int SmallWidth = 17;

    /// <summary>The width of a second plane whose pixel count leaves a SIMD remainder.</summary>
    private const int MediumWidth = 513;

    /// <summary>The width of a large plane.</summary>
    private const int LargeWidth = 1920;

    /// <summary>The height of every benchmark plane.</summary>
    private const int Height = 257;

    /// <summary>The first and last calibration points used by the windowed preview.</summary>
    private static readonly FitsPreviewWindow Window = new(-500, 500);

    /// <summary>The two-dimensional benchmark shape.</summary>
    private ImageSize _size;

    /// <summary>The input packed grayscale pixels.</summary>
    private byte[] _redGreenBlueAlpha = [];

    /// <summary>The output plane for preview benchmarks.</summary>
    private byte[] _preview = [];

    /// <summary>The encoded byte primary image.</summary>
    private byte[] _byteImage = [];

    /// <summary>The encoded signed image with calibration.</summary>
    private byte[] _scientificImage = [];

    /// <summary>The native samples for encode benchmarks.</summary>
    private short[] _stored = [];

    /// <summary>The native samples for raw decode benchmarks.</summary>
    private short[] _raw = [];

    /// <summary>The physical sample buffer for calibrated decode benchmarks.</summary>
    private double[] _physical = [];

    /// <summary>The writer reused between all encoding invocations.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>Gets or sets the width of the benchmark data.</summary>
    [Params(SmallWidth, MediumWidth, LargeWidth)]
    public int Width { get; set; }

    /// <summary>Prepares the independent sample buffers and reserves all output once.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int ScientificRange = 1024;
        const int CalibrationOffset = 16;
        const double CalibrationScale = 1.5;
        const int BlockBytes = 2880;
        const int ReservedBlocks = 2;
        const int Blue = 2;
        const int Alpha = 3;

        _size = new(Width, Height);
        var samples = Width * Height;
        _redGreenBlueAlpha = new byte[_size.RedGreenBlueAlphaByteCount];
        _preview = new byte[_redGreenBlueAlpha.Length];
        _stored = new short[samples];
        _raw = new short[samples];
        _physical = new double[samples];
        _output = new((samples * sizeof(short)) + (BlockBytes * ReservedBlocks));

        for (var pixel = 0; pixel < samples; pixel++)
        {
            var gray = (byte)(pixel & byte.MaxValue);
            var offset = pixel * ImageSize.PixelBytes;
            _redGreenBlueAlpha[offset] = gray;
            _redGreenBlueAlpha[offset + 1] = gray;
            _redGreenBlueAlpha[offset + Blue] = gray;
            _redGreenBlueAlpha[offset + Alpha] = byte.MaxValue;
            _stored[pixel] = (short)((pixel % ScientificRange) - CalibrationOffset);
        }

        FitsImages.Encode(_redGreenBlueAlpha, _size, _output, CancellationToken.None);
        _byteImage = _output.WrittenSpan.ToArray();
        _output.ResetWrittenCount();
        FitsImages.EncodeSamples(_stored, [Width, Height], new(CalibrationScale, CalibrationOffset, short.MinValue), _output, CancellationToken.None);
        _scientificImage = _output.WrittenSpan.ToArray();
    }

    /// <summary>Parses the header without decoding sample values.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize GetSize() => FitsImages.GetSize(_scientificImage, CancellationToken.None);

    /// <summary>Expands native grayscale bytes directly into packed pixels.</summary>
    /// <returns>The preview dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeBytePreview() => FitsImages.Decode(_byteImage, _preview, CancellationToken.None);

    /// <summary>Scans finite physical extrema and renders the calibrated plane.</summary>
    /// <returns>The preview dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeAutomaticPreview() => FitsImages.Decode(_scientificImage, _preview, CancellationToken.None);

    /// <summary>Renders the calibrated image in a preselected physical window.</summary>
    /// <returns>The preview dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeWindowedPreview() => FitsImages.Decode(_scientificImage, _preview, new(0, 0), Window, CancellationToken.None);

    /// <summary>Reads signed samples without computing physical units.</summary>
    /// <returns>The metadata of the selected plane.</returns>
    [Benchmark]
    public FitsImageInformation ReadNativePlane() => FitsImages.ReadRaw(_scientificImage, _raw, CancellationToken.None);

    /// <summary>Reads signed samples and projects them to physical units.</summary>
    /// <returns>The metadata of the selected plane.</returns>
    [Benchmark]
    public FitsImageInformation ReadCalibratedPlane() => FitsImages.ReadPhysical(_scientificImage, _physical, CancellationToken.None);

    /// <summary>Validates and writes the opaque grayscale image.</summary>
    /// <returns>The output byte count.</returns>
    [Benchmark]
    public int EncodeGray()
    {
        _output.ResetWrittenCount();
        FitsImages.Encode(_redGreenBlueAlpha, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes the native sample plane without modifying its sample bits.</summary>
    /// <returns>The output byte count.</returns>
    [Benchmark]
    public int EncodeNative()
    {
        _output.ResetWrittenCount();
        FitsImages.EncodeSamples(_stored, [Width, Height], FitsScaling.Identity, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
