// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks tiles whose packets are all empty while some components have no samples.</summary>
public sealed class Jpeg2000EmptyTileTests
{
    /// <summary>The tile side that covers the tiny odd-origin image.</summary>
    private const int TileSide = 4;

    /// <summary>The spacing of the subsampled components.</summary>
    private const int Spacing = 2;

    /// <summary>Skips a component that has no samples inside an otherwise empty tile.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_EmptyTileWithoutSamplesInASubsampledComponent_FillsTheOthers(CancellationToken token)
    {
        const int Midpoint = 0x80;
        var size = new ImageSize(Spacing, 1);
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, precision), new(new(1, 1), Spacing, 0, 0, Spacing, 1, precision)];
        int[] samples = [Midpoint, Midpoint, Midpoint];
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(1, 1) };
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token);
        var decoded = new int[samples.Length];

        _ = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, decoded, token);

        await Assert.That(decoded.AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Fills only the components that have samples when the whole tile is empty.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_EmptyTileWithEmptyComponents_FillsTheLevelShift(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var shape = new Jpeg2000SubsampledInputOptions(size, new(TileSide, TileSide), 1, 1, Jpeg2000Progression.LayerResolutionComponentPosition, true, false);
        var source = Jpeg2000SubsampledInput.Build(shape, [new(1, 1), new(Spacing, 1), new(1, Spacing)], token);
        var samples = new int[Jpeg2000Header.ColorComponents * size.Width * size.Height];

        var decoded = Jpeg2000Decoder.DecodePlanar(source, samples, token);

        await Assert.That(decoded.Size).IsEqualTo(size);
    }
}
