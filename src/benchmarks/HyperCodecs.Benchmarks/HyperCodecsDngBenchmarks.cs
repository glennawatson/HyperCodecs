// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures DNG sensor samples and rendered preview decoding into reused output.</summary>
public class HyperCodecsDngBenchmarks
{
    /// <summary>The width of the byte-aligned sensor sample.</summary>
    private const int Width = 1025;

    /// <summary>The height of the byte-aligned sensor sample.</summary>
    private const int Height = 769;

    /// <summary>The two RGBA pixels in the rendered preview.</summary>
    private const int PreviewByteCount = 8;

    /// <summary>The packed image used by the metadata and preview cases.</summary>
    private readonly byte[] _packed = DngFixture.Create(true, false, false);

    /// <summary>The byte-aligned image used by the widening case.</summary>
    private readonly byte[] _native = DngFixture.CreateByteImage(Width, Height);

    /// <summary>The two-component lossless JPEG stored as a CFA strip.</summary>
    private readonly byte[] _lossless = DngFixture.Create(true, false, true);

    /// <summary>The caller-owned packed sample buffer.</summary>
    private readonly uint[] _packedOutput = new uint[DngFixture.Width * DngFixture.Height];

    /// <summary>The caller-owned large sample buffer.</summary>
    private readonly uint[] _nativeOutput = new uint[Width * Height];

    /// <summary>The caller-owned preview pixel buffer.</summary>
    private readonly byte[] _preview = new byte[PreviewByteCount];

    /// <summary>Reads Digital Negative camera and raw layout metadata.</summary>
    /// <returns>The camera model string.</returns>
    [Benchmark]
    public string ReadMetadata() => DngImages.ReadMetadata(_packed, CancellationToken.None).UniqueCameraModel;

    /// <summary>Reads the original camera model from the first directory without decoding text.</summary>
    /// <returns>The last byte of the camera model.</returns>
    [Benchmark]
    public byte ReadUniqueCameraModel() => DngImages.ReadUniqueCameraModel(_packed, CancellationToken.None)[^1];

    /// <summary>Unpacks 12-bit CFA sample rows.</summary>
    /// <returns>The final sensor value.</returns>
    [Benchmark]
    public uint DecodePackedRaw()
    {
        _ = DngImages.DecodeRaw(_packed, _packedOutput, CancellationToken.None);
        return _packedOutput[^1];
    }

    /// <summary>Widens a byte-aligned CFA image into the reusable buffer.</summary>
    /// <returns>The final sensor value.</returns>
    [Benchmark]
    public uint DecodeByteRaw()
    {
        _ = DngImages.DecodeRaw(_native, _nativeOutput, CancellationToken.None);
        return _nativeOutput[^1];
    }

    /// <summary>Reconstructs the 12-bit sensor values from lossless JPEG.</summary>
    /// <returns>The final sensor value.</returns>
    [Benchmark]
    public uint DecodeLosslessJpegRaw()
    {
        _ = DngImages.DecodeRaw(_lossless, _packedOutput, CancellationToken.None);
        return _packedOutput[^1];
    }

    /// <summary>Decodes the RGB thumbnail into the reusable buffer.</summary>
    /// <returns>The final channel.</returns>
    [Benchmark]
    public byte DecodePreview()
    {
        _ = DngImages.DecodePreview(_packed, _preview, CancellationToken.None);
        return _preview[^1];
    }
}
