// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks position-ordered packet reading with empty resolutions and with more levels than the inline readers support.</summary>
public sealed class Jpeg2000PositionProgressionTests
{
    /// <summary>The number of decomposition levels beyond the inline reader limit.</summary>
    private const int DeepLevels = Jpeg2000Header.MaximumLevels + 2;

    /// <summary>The multiplier that varies the pixels.</summary>
    private const int Pattern = 29;

    /// <summary>The number of decomposition levels that leave coarse resolutions empty.</summary>
    private const int EmptyLevels = Jpeg2000Header.MaximumLevels;

    /// <summary>The side of the deep image.</summary>
    private const int DeepSide = 19;

    /// <summary>The side of the image whose coarse resolutions are empty.</summary>
    private const int SmallSide = 3;

    /// <summary>The single quality layer.</summary>
    private const ushort OneLayer = 1;

    /// <summary>The fixture's three component sample spacings.</summary>
    private static readonly Jpeg2000SubsampledInputSampling[] Samplings = [new(1, 1), new(2, 1), new(1, 2)];

    /// <summary>Decodes deep position-ordered streams the same way as the layer-ordered encoding of the same samples.</summary>
    /// <param name="order">The position-based progression.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000Progression.ResolutionPositionComponentLayer)]
    [Arguments(Jpeg2000Progression.PositionComponentResolutionLayer)]
    [Arguments(Jpeg2000Progression.ComponentPositionResolutionLayer)]
    public async Task DecodePlanar_MoreLevelsThanTheInlineReaders_MatchesTheLayerOrder(Jpeg2000Progression order, CancellationToken token)
    {
        var pixels = new byte[DeepSide * DeepSide];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = unchecked((byte)(index * Pattern));
        }

        var layout = new Jpeg2000PackedLayout(new(DeepSide, DeepSide), 1, Jpeg2000SamplePrecision.ByteBits);
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = DeepLevels };
        var source = new ArrayBufferWriter<byte>();
        var reference = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(pixels, layout, options with { Progression = order }, source, token);
        Jpeg2000Encoder.EncodePackedCodestream(pixels, layout, options, reference, token);
        var actual = new int[pixels.Length];
        var expected = new int[pixels.Length];

        _ = Jpeg2000Decoder.DecodePlanar(source.WrittenSpan, actual, token);
        _ = Jpeg2000Decoder.DecodePlanar(reference.WrittenSpan, expected, token);

        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Decodes position-ordered streams the same way as the layer-ordered encoding of the same samples.</summary>
    /// <param name="order">The position-based progression.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="side">The image side.</param>
    /// <param name="oddOrigin">Whether the image starts at an odd coordinate.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000Progression.ResolutionPositionComponentLayer, EmptyLevels, SmallSide, true)]
    [Arguments(Jpeg2000Progression.PositionComponentResolutionLayer, EmptyLevels, SmallSide, true)]
    [Arguments(Jpeg2000Progression.ComponentPositionResolutionLayer, EmptyLevels, SmallSide, true)]
    public async Task DecodePlanar_PositionOrder_MatchesTheLayerOrder(Jpeg2000Progression order, int levels, int side, bool oddOrigin, CancellationToken token) =>
        await Assert.That(MatchesLayerOrder(order, levels, side, oddOrigin, Samplings, token)).IsTrue();

    /// <summary>Decodes single-layer position-ordered streams with unsampled components and empty coarse resolutions.</summary>
    /// <param name="order">The position-based progression.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000Progression.ResolutionPositionComponentLayer)]
    [Arguments(Jpeg2000Progression.PositionComponentResolutionLayer)]
    [Arguments(Jpeg2000Progression.ComponentPositionResolutionLayer)]
    public async Task DecodePlanar_UnsampledPositionOrder_SkipsEmptyResolutions(Jpeg2000Progression order, CancellationToken token) =>
        await Assert.That(MatchesLayerOrder(order, EmptyLevels, SmallSide, true, [new(1, 1), new(1, 1), new(1, 1)], token)).IsTrue();

    /// <summary>Decodes a sampled single-layer stream that declare a block style which keeps the packet layout.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_SampledComponentsWithBlockStyle_ReadsThePackets(CancellationToken token)
    {
        const int Side = 5;
        const int StyleOffset = 12;
        const byte ResetContexts = 0x02;
        var size = new ImageSize(Side, Side);
        var shape = new Jpeg2000SubsampledInputOptions(size, size, 1, OneLayer, Jpeg2000Progression.LayerResolutionComponentPosition, false, false);
        var source = Jpeg2000SubsampledInput.Build(shape, Samplings, token);
        source[source.AsSpan().IndexOf<byte>([0xFF, 0x52]) + StyleOffset] = ResetContexts;
        var decoded = new int[Side * Side * Jpeg2000Header.ColorComponents];

        var information = Jpeg2000Decoder.DecodePlanar(source, decoded, token);

        await Assert.That(information.Size).IsEqualTo(size);
    }

    /// <summary>Decodes a position-ordered stream at a reduced resolution and keeps the packets of the omitted levels in order.</summary>
    /// <param name="order">The position-based progression.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000Progression.ResolutionPositionComponentLayer)]
    [Arguments(Jpeg2000Progression.PositionComponentResolutionLayer)]
    [Arguments(Jpeg2000Progression.ComponentPositionResolutionLayer)]
    public async Task DecodePlanar_UnsampledPositionOrderReduced_MatchesTheLayerOrder(Jpeg2000Progression order, CancellationToken token)
    {
        const int Side = 9;
        const int Levels = 2;
        var size = new ImageSize(Side, Side);
        var shape = new Jpeg2000SubsampledInputOptions(size, size, Levels, OneLayer, order, false, true);
        Jpeg2000SubsampledInputSampling[] unit = [new(1, 1), new(1, 1), new(1, 1)];
        var source = Jpeg2000SubsampledInput.Build(shape, unit, token);
        var reference = Jpeg2000SubsampledInput.Build(shape with { Order = Jpeg2000Progression.LayerResolutionComponentPosition }, unit, token);
        var actual = new int[Side * Side * Jpeg2000Header.ColorComponents];
        var expected = new int[actual.Length];

        var first = Jpeg2000Decoder.DecodePlanar(source, actual, 1, token);
        var second = Jpeg2000Decoder.DecodePlanar(reference, expected, 1, token);

        await Assert.That(first).IsEqualTo(second);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Compares a position-ordered stream against the layer-ordered encoding of the same samples.</summary>
    /// <param name="order">The position-based progression.</param>
    /// <param name="levels">The decomposition level count.</param>
    /// <param name="side">The image side.</param>
    /// <param name="oddOrigin">Whether the image origin is odd.</param>
    /// <param name="samplings">The component sample spacings.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether both streams decode identically.</returns>
    private static bool MatchesLayerOrder(Jpeg2000Progression order, int levels, int side, bool oddOrigin, Jpeg2000SubsampledInputSampling[] samplings, CancellationToken token)
    {
        var size = new ImageSize(side, side);
        var shape = new Jpeg2000SubsampledInputOptions(size, size, levels, OneLayer, order, oddOrigin, true);
        var source = Jpeg2000SubsampledInput.Build(shape, samplings, token);
        var reference = Jpeg2000SubsampledInput.Build(shape with { Order = Jpeg2000Progression.LayerResolutionComponentPosition }, samplings, token);
        var actual = new int[side * side * Jpeg2000Header.ColorComponents];
        var expected = new int[actual.Length];

        var first = Jpeg2000Decoder.DecodePlanar(source, actual, token);
        var second = Jpeg2000Decoder.DecodePlanar(reference, expected, token);

        return first == second && actual.AsSpan().SequenceEqual(expected);
    }
}
