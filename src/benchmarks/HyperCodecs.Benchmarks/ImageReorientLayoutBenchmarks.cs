// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Measures how the tile shape changes the cost of a quarter turn. Rows of 4 with columns covering the whole width is the untiled
/// strip copy; larger tiles keep each source cache line in use until all of its pixels are written.
/// </summary>
public class ImageReorientLayoutBenchmarks
{
    /// <summary>The source pixels.</summary>
    private uint[] _source = [];

    /// <summary>The destination pixels.</summary>
    private uint[] _destination = [];

    /// <summary>The source size.</summary>
    private ImageSize _size;

    /// <summary>The tile.</summary>
    private ReorientTile _tile;

    /// <summary>Gets or sets the source width; the height is nine sixteenths of it.</summary>
    [Params(3840, 7680)]
    public int Width { get; set; }

    /// <summary>Gets or sets the tile as rows by columns; 4x0 is untiled.</summary>
    [Params("4x0", "8x64", "16x64", "32x32", "32x64")]
    public string Tile { get; set; } = "16x64";

    /// <summary>Prepares the frames and the tile.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 9_101;
        const int HeightParts = 9;
        const int WidthParts = 16;
        _size = new(Width, Width / WidthParts * HeightParts);
        _source = MemoryMarshal.Cast<byte, uint>(BenchmarkPixels.Premultiplied(_size, Seed)).ToArray();
        _destination = new uint[_source.Length];
        var parts = Tile.Split('x');
        var columns = int.Parse(parts[1], CultureInfo.InvariantCulture);
        _tile = new(int.Parse(parts[0], CultureInfo.InvariantCulture), columns > 0 ? columns : int.MaxValue);
    }

    /// <summary>Turns the frame a quarter clockwise through the chosen tile.</summary>
    /// <returns>The first pixel, so the work is observed.</returns>
    [Benchmark]
    public uint Turn()
    {
        var layout = ImageBufferLayout.Packed(new(_size.Height, _size.Width));
        var steps = ReorientSteps.For(new(0, 0, _size.Width, _size.Height), _size.Width, ExifOrientation.RightTop);
        ReorientRows.Copy(_source, _destination, layout, steps, new(false, true, _tile), CancellationToken.None);
        return _destination[0];
    }
}
