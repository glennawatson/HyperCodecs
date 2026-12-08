// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures packed image sample conversion through grayscale, matrix and tabular ICC transforms.</summary>
public class IccPackedRowBenchmarks
{
    /// <summary>The width of a high-resolution image row.</summary>
    private const int Pixels = 4096;

    /// <summary>The number of bits in a byte sample.</summary>
    private const int ByteDepth = 8;

    /// <summary>The number of bits in one nibble.</summary>
    private const int NibbleDepth = 4;

    /// <summary>The width of one big-endian word sample.</summary>
    private const int WordDepth = 16;

    /// <summary>The caller-owned opaque or straight-alpha blue-green-red-alpha output.</summary>
    private readonly byte[] _destination = new byte[Pixels * ImageSize.PixelBytes];

    /// <summary>The packed one-bit monochrome samples.</summary>
    private readonly byte[] _grayBits = new byte[Pixels / ByteDepth];

    /// <summary>The three interleaved red-green-blue nibbles in each matrix-profile pixel.</summary>
    private readonly byte[] _redGreenBlueNibbles = new byte[Pixels * IccLookupTestInput.Outputs * NibbleDepth / ByteDepth];

    /// <summary>The packed cyan-magenta-yellow-black byte components.</summary>
    private readonly byte[] _deviceBytes = new byte[Pixels * IccLookupTestInput.Channels];

    /// <summary>The packed big-endian cyan-magenta-yellow-black word components.</summary>
    private readonly byte[] _deviceWords = new byte[Pixels * IccLookupTestInput.Channels * sizeof(ushort)];

    /// <summary>A synthetic varying straight alpha row.</summary>
    private readonly byte[] _opacity = new byte[Pixels];

    /// <summary>The original grayscale transfer profile.</summary>
    private byte[] _gray = [];

    /// <summary>The original red-green-blue matrix profile.</summary>
    private byte[] _matrix = [];

    /// <summary>The original cyan-magenta-yellow-black lookup profile.</summary>
    private byte[] _lookup = [];

    /// <summary>Prepares deterministic scanlines and original ICC profiles.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 2401;
        var random = new SeededRandom(Seed);
        random.NextBytes(_grayBits);
        random.NextBytes(_redGreenBlueNibbles);
        random.NextBytes(_deviceBytes);
        random.NextBytes(_deviceWords);
        random.NextBytes(_opacity);
        _gray = IccRenderingTestProfile.CreateGray(lab: false);
        _matrix = IccRenderingTestProfile.CreateMatrix(CancellationToken.None);
        _lookup = IccRenderingTestProfile.CreateLookup(staged: true, lab: true, relative: true);
    }

    /// <summary>Decodes a packed monochrome row with full opacity.</summary>
    [Benchmark]
    public void GrayOneBit() => Matrix(_gray, new(_grayBits, Pixels, 1));

    /// <summary>Expands successive red-green-blue nibbles directly into the matrix transform.</summary>
    [Benchmark]
    public void MatrixFourBit() => Matrix(_matrix, new(_redGreenBlueNibbles, Pixels, NibbleDepth));

    /// <summary>Applies the lookup to 8-bit device samples with separate alpha.</summary>
    [Benchmark]
    public void LookupEightBit() => Lookup(new(_deviceBytes, Pixels, ByteDepth, [], _opacity));

    /// <summary>Applies the lookup to 16-bit samples with inverted cyan and separate alpha.</summary>
    [Benchmark]
    public void LookupSixteenBitDecoded() => Lookup(new(_deviceWords, Pixels, WordDepth, [1, 0, 0, 1, 0, 1, 0, 1], _opacity));

    /// <summary>Converts one row through the monochrome or red-green-blue ICC profile.</summary>
    /// <param name="bytes">The original profile bytes.</param>
    /// <param name="row">The packed row without quantization to RGB8.</param>
    private void Matrix(ReadOnlySpan<byte> bytes, scoped IccPackedRow row)
    {
        var token = CancellationToken.None;
        IccMatrixTransform.Read(IccProfile.Read(bytes, token), token).TransformToBlueGreenRedAlpha(row, _destination, token);
    }

    /// <summary>Converts the supplied row through the cyan-magenta-yellow-black lookup.</summary>
    /// <param name="row">The packed row and optional decode endpoints.</param>
    private void Lookup(scoped IccPackedRow row)
    {
        var token = CancellationToken.None;
        IccLookupTransform.Read(IccProfile.Read(_lookup, token), token).TransformToBlueGreenRedAlpha(row, _destination, token);
    }
}
