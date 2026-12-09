// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the Part 1 code-block style combinations through the encoder and packet reader.</summary>
public sealed class Jpeg2000BlockEncodingTests
{
    /// <summary>Round-trips all six independent flags in each combination.</summary>
    /// <param name="layers">The number of quality layers.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task EncodePlanarCodestream_EachStyle_PreservesSamplesAndSignalsCod(int layers, CancellationToken token)
    {
        const int Width = 29;
        const int Height = 25;
        const int Seed = 5419;
        const int Count = (int)Jpeg2000BlockStyle.All + 1;
        var failures = new List<Jpeg2000BlockStyle>();
        for (var flags = 0; flags < Count; flags++)
        {
            var style = (Jpeg2000BlockStyle)flags;
            if (!RoundTrip(new(Width, Height), layers, style, Seed, token))
            {
                failures.Add(style);
            }
        }

        await Assert.That(failures.Count).IsEqualTo(0).Because(string.Join(", ", failures));
    }

    /// <summary>Varies the stripe edges, sample patterns, layer counts and code-block flags.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    [Test]
    public void EncodePlanarCodestream_RandomBlockStyles_AreLossless(CancellationToken token)
    {
        const int MaximumSide = 29;
        const int MaximumLayers = 6;
        const int Cases = 96;
        Gen.Select(
                Gen.Int[1, MaximumSide],
                Gen.Int[1, MaximumSide],
                Gen.Int[1, MaximumLayers],
                Gen.Int[0, (int)Jpeg2000BlockStyle.All],
                Gen.Int,
                static (width, height, layers, style, seed) => new Input(new(width, height), layers, (Jpeg2000BlockStyle)style, seed))
            .Sample(input => RoundTrip(input.Size, input.Layers, input.Style, input.Seed, token), iter: Cases, threads: 1);
    }

    /// <summary>Rejects unassigned style bits before output begins.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_ReservedStyleBits_RejectsOptions(CancellationToken token)
    {
        const int Reserved = 0x40;
        var size = new ImageSize(1, 1);
        var options = Jpeg2000EncodingOptions.Default with { BlockStyle = (Jpeg2000BlockStyle)Reserved };
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream([0], size, [plane], options, output, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks the samples and advertised coding parameters of one generated image.</summary>
    /// <param name="size">The input dimensions.</param>
    /// <param name="layers">The quality layer count.</param>
    /// <param name="style">The explicit block style.</param>
    /// <param name="seed">The random sample seed.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>Whether the flags and samples survived.</returns>
    private static bool RoundTrip(ImageSize size, int layers, Jpeg2000BlockStyle style, int seed, CancellationToken token)
    {
        const int Levels = 2;
        const int TileWidth = 17;
        const int TileHeight = 13;
        const int BlockWidth = 8;
        const int BlockHeight = 4;
        var input = new int[size.Width * size.Height];
        var random = new SeededRandom(seed);
        foreach (ref var sample in input.AsSpan())
        {
            sample = random.Next(ushort.MaxValue + 1);
        }

        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.MaximumNativeBits, false));
        var options = new Jpeg2000EncodingOptions(Levels, new(TileWidth, TileHeight), default, (ushort)layers, 0)
        {
            BlockStyle = style,
            CodeBlockSize = new(BlockWidth, BlockHeight),
            PacketMarkers = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader,
        };
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(input, size, [plane], options, output, token);
        var source = output.WrittenSpan;
        var coding = Jpeg2000Header.ReadMainHeader(source, Jpeg2000Header.ReadSize(source), validatedPrecision: true, token).Coding;
        var actual = new int[input.Length];
        var information = Jpeg2000Decoder.DecodePlanar(source, actual, token);
        return information.Size == size && coding.BlockStyle == style && actual.AsSpan().SequenceEqual(input);
    }

    /// <summary>Groups one generated coding case.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Layers">The quality layer count.</param>
    /// <param name="Style">The explicit Part 1 block style flags.</param>
    /// <param name="Seed">The sample seed.</param>
    private readonly record struct Input(ImageSize Size, int Layers, Jpeg2000BlockStyle Style, int Seed);
}
