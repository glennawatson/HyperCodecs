// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.IO.Compression;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Compression;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares caller-owned expansion with the stream inflater for each Deflate block kind.</summary>
public class HyperCodecsZlibBenchmarks
{
    /// <summary>A short payload using the standard fixed Huffman table.</summary>
    private const string Fixed = "Fixed";

    /// <summary>A long payload using a dynamic Huffman table.</summary>
    private const string Dynamic = "Dynamic";

    /// <summary>A byte-aligned payload stored without compression.</summary>
    private const string Stored = "Stored";

    /// <summary>A repeated tile-sized payload.</summary>
    private const string RepeatTile = "RepeatTile";

    /// <summary>A repeated strip-sized payload.</summary>
    private const string RepeatStrip = "RepeatStrip";

    /// <summary>A tile-sized payload stored without compression.</summary>
    private const string StoredTile = "StoredTile";

    /// <summary>A strip-sized payload stored without compression.</summary>
    private const string StoredStrip = "StoredStrip";

    /// <summary>The encoded bytes, prepared before measurement.</summary>
    private byte[] _encoded = [];

    /// <summary>The output span reused across iterations.</summary>
    private byte[] _expanded = [];

    /// <summary>Gets or sets the payload used by the benchmark.</summary>
    [Params(Fixed, Dynamic, Stored, RepeatTile, RepeatStrip, StoredTile, StoredStrip)]
    public string BlockKind { get; set; } = Fixed;

    /// <summary>Builds an independent zlib member and allocates the caller's output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int LargeBytes = 80_000;
        const int TileBytes = 256;
        const int StripBytes = 4_096;
        var original = BlockKind switch
        {
            Fixed => "pattern-pattern-pattern"u8.ToArray(),
            RepeatTile or StoredTile => new byte[TileBytes],
            RepeatStrip or StoredStrip => new byte[StripBytes],
            _ => new byte[LargeBytes],
        };
        if (BlockKind != Fixed)
        {
            original.AsSpan().Fill(byte.MaxValue);
        }

        using var stream = new MemoryStream();
        var level = BlockKind is Stored or StoredTile or StoredStrip ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
        using (var writer = new ZLibStream(stream, level, leaveOpen: true))
        {
            writer.Write(original);
        }

        _encoded = stream.ToArray();
        _expanded = new byte[original.Length];
    }

    /// <summary>Expands the prepared member with the framework stream API.</summary>
    /// <returns>The first decoded byte.</returns>
    /// <exception cref="InvalidDataException">The prepared member expands past the destination.</exception>
    [Benchmark(Baseline = true)]
    public byte DecodeStream()
    {
        using var source = new MemoryStream(_encoded, writable: false);
        using var decoder = new ZLibStream(source, CompressionMode.Decompress);
        decoder.ReadExactly(_expanded);
        if (decoder.ReadByte() != -1)
        {
            throw new InvalidDataException("The benchmark member expands past the destination.");
        }

        return _expanded[0];
    }

    /// <summary>Expands directly into the output with the managed TIFF fallback.</summary>
    /// <returns>The first decoded byte.</returns>
    [Benchmark]
    public byte DecodeManaged()
    {
        Zlib.Decode(_encoded, _expanded, CancellationToken.None);
        return _expanded[0];
    }
}
