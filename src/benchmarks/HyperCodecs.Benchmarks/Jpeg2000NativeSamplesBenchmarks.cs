// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures tiled JPX-style component reconstruction into reusable planes.</summary>
public class Jpeg2000NativeSamplesBenchmarks
{
    /// <summary>The odd width of the generated image.</summary>
    private const int Width = 519;

    /// <summary>The odd height of the generated image.</summary>
    private const int Height = 399;

    /// <summary>The side of each nominal tile.</summary>
    private const int TileSide = 128;

    /// <summary>The number of encoded dyadic decompositions.</summary>
    private const int Levels = 3;

    /// <summary>The JP2 file used by the benchmark.</summary>
    private byte[] _encoded = [];

    /// <summary>The JP2 stream with its first three components marked for inverse transformation.</summary>
    private byte[] _transformed = [];

    /// <summary>The reusable native output planes.</summary>
    private int[] _destination = [];

    /// <summary>Gets or sets whether the stream uses the irreversible transform.</summary>
    [Params(false, true)]
    public bool Lossy { get; set; }

    /// <summary>Gets or sets the number of finest resolutions to omit.</summary>
    [Params(0, 1, 2, Levels)]
    public int Reduction { get; set; }

    /// <summary>Builds an odd-size tiled image with a smooth RGB gradient and a distinct opacity plane.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _encoded = CreateSample(Lossy, 1);
        _transformed = WithComponentTransform(_encoded);
        Span<Jpeg2000SamplePrecision> precisions = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumComponents];
        _destination = new int[Jpeg2000Decoder.GetComponentInformation(_encoded, precisions, Reduction, CancellationToken.None).SampleCount];
    }

    /// <summary>Decodes all planes without projecting them into RGBA.</summary>
    /// <returns>The native component layout.</returns>
    [Benchmark]
    public Jpeg2000ComponentInformation Decode() => Jpeg2000Decoder.DecodeComponents(_encoded, _destination, Reduction, CancellationToken.None);

    /// <summary>Decodes all planes and applies the reversible or irreversible component transform.</summary>
    /// <returns>The native component layout.</returns>
    [Benchmark]
    public Jpeg2000ComponentInformation DecodeWithComponentTransform() => Jpeg2000Decoder.DecodeComponents(_transformed, _destination, Reduction, CancellationToken.None);

    /// <summary>Builds a tiled sample with three gradient colour planes and a distinct opacity plane.</summary>
    /// <param name="lossy">Whether to encode with the irreversible transform.</param>
    /// <param name="layers">The number of quality layers.</param>
    /// <returns>The encoded JP2 image.</returns>
    internal static byte[] CreateSample(bool lossy, ushort layers)
    {
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                const int Blue = 2;
                var pixel = ((y * Width) + x) * ImageSize.PixelBytes;
                pixels[pixel] = (byte)x;
                pixels[pixel + 1] = (byte)y;
                pixels[pixel + Blue] = (byte)((x + y) >> 1);
                pixels[pixel + ImageSize.PixelBytes - 1] = (byte)(x ^ y);
            }
        }

        var writer = new ArrayBufferWriter<byte>();
        var options = new Jpeg2000EncodingOptions(Levels, new(TileSide, TileSide), default, layers, lossy ? 1F : 0F);
        Jpeg2000Encoder.EncodeJp2(pixels, size, options, writer, CancellationToken.None);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Marks the generated sample planes as transform input using the COD transform flag.</summary>
    /// <param name="source">The JP2 file produced by setup.</param>
    /// <returns>The same packet data with component transformation enabled.</returns>
    private static byte[] WithComponentTransform(ReadOnlySpan<byte> source)
    {
        const int TransformOffset = sizeof(uint) + sizeof(uint);
        var codestream = Jp2Boxes.GetCodestream(source, CancellationToken.None);
        var layout = Jpeg2000Header.ReadSize(codestream);
        var main = Jpeg2000Header.ReadMainHeader(codestream, layout, CancellationToken.None);
        _ = source.Overlaps(codestream, out var streamOffset);
        var header = codestream[layout.Position..main.FirstTile];
        var marker = header.IndexOf((ReadOnlySpan<byte>)[0xFF, 0x52]);
        var transformed = source.ToArray();
        transformed[streamOffset + layout.Position + marker + TransformOffset] = 1;
        return transformed;
    }
}
