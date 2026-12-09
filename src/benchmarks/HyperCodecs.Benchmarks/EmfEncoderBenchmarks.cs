// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Emf;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures original EMF writing into a reserved output buffer.</summary>
public class EmfEncoderBenchmarks
{
    /// <summary>The side length of a single-pixel image for scalar conversion.</summary>
    private const int ScalarEdge = 1;

    /// <summary>The side length for an image spanning several swizzle blocks.</summary>
    private const int MediumEdge = 257;

    /// <summary>The side length for a larger image with a vector tail.</summary>
    private const int LargeEdge = 1_025;

    /// <summary>The capacity reserved for the EMF control and drawing headers.</summary>
    private const int HeaderCapacity = 256;

    /// <summary>The deterministic seed for the RGBA input bytes.</summary>
    private const int Seed = 0x454D46;

    /// <summary>The writer whose capacity is reserved during setup.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>The generated straight-alpha pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>The dimensions of the current input.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the horizontal and vertical dimensions in pixels.</summary>
    [Params(ScalarEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Reserves the encoded capacity and prepares deterministic input.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(_pixels);
        _output = new(_pixels.Length + HeaderCapacity);
    }

    /// <summary>Encodes the pre-generated image as an original EMF.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        EmfEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
