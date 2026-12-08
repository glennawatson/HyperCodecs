// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.TestData;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures enhanced metafile replay into a reused RGBA buffer.</summary>
public class HyperCodecsEmfBenchmarks
{
    /// <summary>The packed output buffer reused by each decode.</summary>
    private readonly byte[] _output = new byte[EmfFixture.Size.RedGreenBlueAlphaByteCount];

    /// <summary>The recorded metafile with layered primitives and graphics state changes.</summary>
    private readonly byte[] _source = EmfFixture.Create();

    /// <summary>A metafile with a full-surface, uncompressed BGRX transfer.</summary>
    private readonly byte[] _deviceIndependentBitmap = EmfFixture.CreateDeviceIndependentBitmap(EmfFixture.Size, topDown: false);

    /// <summary>Replays the enhanced metafile without allocating a destination.</summary>
    /// <returns>The resulting dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeEmf() => EmfImages.Decode(_source, _output, CancellationToken.None);

    /// <summary>Replays an embedded bitmap through the packed pixel conversion path.</summary>
    /// <returns>The resulting dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeEmfDeviceIndependentBitmap() => EmfImages.Decode(_deviceIndependentBitmap, _output, CancellationToken.None);
}
