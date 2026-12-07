// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures VP8 filtering on reproducible stepped luma and chroma planes.</summary>
public class HyperCodecsVp8LoopFilterBenchmarks
{
    /// <summary>The padded luma width in samples.</summary>
    private const int Width = 256;

    /// <summary>The padded luma height in samples.</summary>
    private const int Height = 192;

    /// <summary>The number of luma samples.</summary>
    private const int LumaLength = Width * Height;

    /// <summary>The number of samples in either chroma plane.</summary>
    private const int ChromaLength = (Width >> 1) * (Height >> 1);

    /// <summary>The initial reconstruction size, including both chroma planes.</summary>
    private const int PlaneLength = LumaLength + (LumaLength >> 1);

    /// <summary>The number of macroblocks in the padded reconstruction.</summary>
    private const int BlockCount = (Width / Vp8Decode.MacroblockEdge) * (Height / Vp8Decode.MacroblockEdge);

    /// <summary>The filter level for both filter types.</summary>
    private const int FilterLevel = 37;

    /// <summary>The starting luma or chroma sample in the synthetic pattern.</summary>
    private const int StartSample = 96;

    /// <summary>The mask that bounds the stepped pattern.</summary>
    private const int PatternMask = 15;

    /// <summary>The difference in sample value between adjacent steps.</summary>
    private const int PatternStep = 4;

    /// <summary>The original reconstruction copied before each operation.</summary>
    private readonly byte[] _source = new byte[PlaneLength];

    /// <summary>The reused filter output.</summary>
    private readonly byte[] _pixels = new byte[PlaneLength];

    /// <summary>The filter metadata for the frame.</summary>
    private readonly Vp8LoopFilterBlock[] _blocks = new Vp8LoopFilterBlock[BlockCount];

    /// <summary>Builds boundaries with both horizontal and vertical sample changes.</summary>
    [GlobalSetup]
    public void Setup()
    {
        Fill(_source.AsSpan(0, LumaLength), Width);
        Fill(_source.AsSpan(LumaLength, ChromaLength), Width >> 1);
        Fill(_source.AsSpan(LumaLength + ChromaLength, ChromaLength), Width >> 1);
        Array.Fill(_blocks, new(SubblockMode: true, FilterInner: true));
    }

    /// <summary>Copies the original plane data without filtering.</summary>
    /// <returns>The first sample, after the copy that both filter cases also perform.</returns>
    [Benchmark(Baseline = true)]
    public byte Copy()
    {
        _source.AsSpan().CopyTo(_pixels);
        return _pixels[0];
    }

    /// <summary>Measures the simple filter on luma, including the input copy.</summary>
    /// <returns>A filtered luma sample.</returns>
    [Benchmark]
    public byte CopyAndFilterSimple() => CopyAndFilter(simple: true);

    /// <summary>Measures the normal filter on luma and chroma, including the input copy.</summary>
    /// <returns>A filtered luma sample.</returns>
    [Benchmark]
    public byte CopyAndFilterNormal() => CopyAndFilter(simple: false);

    /// <summary>Fills a plane with a stepped diagonal pattern aligned to coefficient blocks.</summary>
    /// <param name="plane">The luma or chroma samples.</param>
    /// <param name="stride">The row width in samples.</param>
    private static void Fill(Span<byte> plane, int stride)
    {
        for (var y = 0; y < plane.Length / stride; y++)
        {
            for (var x = 0; x < stride; x++)
            {
                var block = (y / Vp8Coefficients.Edge) + (x / Vp8Coefficients.Edge);
                plane[(y * stride) + x] = (byte)(StartSample + ((block & PatternMask) * PatternStep));
            }
        }
    }

    /// <summary>Resets the output and applies one selected filter.</summary>
    /// <param name="simple">Whether to use the luma-only simple filter.</param>
    /// <returns>A filtered sample on an internal horizontal boundary.</returns>
    private byte CopyAndFilter(bool simple)
    {
        _source.AsSpan().CopyTo(_pixels);
        Vp8LoopFilter.Apply(new(_pixels, Width, Height), _blocks, new(simple, FilterLevel, 0, 0, 0), CancellationToken.None);
        return _pixels[Width * Vp8Coefficients.Edge];
    }
}
