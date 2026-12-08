// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks Modular predictors, tree properties and transforms with codestreams built bit by bit.</summary>
public sealed class JpegXlModularStreamTests
{
    /// <summary>The token of a threshold of minus five hundred.</summary>
    private const uint LowThreshold = 0x3E7;

    /// <summary>The width of the tree prefix codes that carry that threshold.</summary>
    private const int WideTreeLog = 0x0A;

    /// <summary>The token of a residual of minus one.</summary>
    private const uint MinusOne = 0x01;

    /// <summary>The multiplier exponent token that scales a unit residual past the supported range.</summary>
    private const uint LargeMultiplierLog = 0x14;

    /// <summary>The property number whose token is one past the largest a tree may name.</summary>
    private const uint LastProperty = 0x100;

    /// <summary>The width of tree prefix codes that can carry that token.</summary>
    private const int PropertyTreeLog = 0x09;

    /// <summary>The token of a residual of plus three hundred.</summary>
    private const uint OversizedSample = 0x258;

    /// <summary>The token of a residual of plus one.</summary>
    private const uint PlusOne = 0x02;

    /// <summary>The token of a residual of plus five.</summary>
    private const uint PlusFive = 0x0A;

    /// <summary>The weighted predictor number.</summary>
    private const uint WeightedPredictor = 0x06;

    /// <summary>The number of samples in the three by two images.</summary>
    private const int ThreeByTwo = 0x06;

    /// <summary>The number of samples in the two by two images.</summary>
    private const int TwoByTwo = 0x04;

    /// <summary>The width of the wider test images.</summary>
    private const int Wide = 0x03;

    /// <summary>The width and height of the square test images.</summary>
    private const int Square = 0x02;

    /// <summary>The red, green and blue token of a fully opaque palette.</summary>
    private const int Opaque = 0xFF;

    /// <summary>The first token of the red plane that gives interesting previous-channel properties.</summary>
    private const uint RedSample = 0x06;

    /// <summary>Decodes a prediction from each of several predictors.</summary>
    /// <param name="predictor">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(typeof(JpegXlStreamCases), nameof(JpegXlStreamCases.Predictors))]
    public async Task Decode_Predictor_ReturnsTheExpectedPlane(JpegXlPlaneCase predictor, CancellationToken cancellationToken)
    {
        var group = new JpegXlTestGroup(new(Wide, Square), [JpegXlTestNode.Leaf(predictor.Predictor)], Channels(ThreeByTwo, PlusOne));
        var pixels = Decode(group, cancellationToken);
        await Assert.That(Plane(pixels, 0).SequenceEqual(predictor.Plane)).IsTrue();
    }

    /// <summary>Chooses between two leaves by a property of the sample.</summary>
    /// <param name="property">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(typeof(JpegXlStreamCases), nameof(JpegXlStreamCases.Properties))]
    public async Task Decode_PropertySplit_ChoosesTheLeaf(JpegXlPropertyCase property, CancellationToken cancellationToken)
    {
        JpegXlTestNode[] tree = [JpegXlTestNode.Split(property.Property, property.Threshold), JpegXlTestNode.Leaf(0), new(0, 0, 0, 1, 0)];
        var group = new JpegXlTestGroup(new(Square, Square), tree, Channels(TwoByTwo, PlusFive));
        var pixels = Decode(group, cancellationToken);
        await Assert.That(Plane(pixels, 0).SequenceEqual(property.Plane)).IsTrue();
    }

    /// <summary>Chooses between two leaves by the weighted predictor error, with a threshold below any error.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_WeightedErrorSplit_ChoosesTheLeaf(CancellationToken cancellationToken)
    {
        JpegXlTestNode[] tree = [JpegXlTestNode.Split(JpegXlStreamCases.WeightedErrorProperty, LowThreshold), JpegXlTestNode.Leaf(0), new(0, 0, 0, 1, 0)];
        var group = new JpegXlTestGroup(new(Square, Square), tree, Channels(TwoByTwo, PlusFive)) { TreeLog = WideTreeLog };
        var pixels = Decode(group, cancellationToken);
        byte[] expected = [0x05, 0x05, 0x05, 0x05];
        await Assert.That(Plane(pixels, 0).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Chooses between two leaves by a property of the previous channel.</summary>
    /// <param name="property">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(typeof(JpegXlStreamCases), nameof(JpegXlStreamCases.PreviousChannelProperties))]
    public async Task Decode_PreviousChannelProperty_ChoosesTheLeaf(JpegXlPropertyCase property, CancellationToken cancellationToken)
    {
        JpegXlTestNode[] tree =
        [
            JpegXlTestNode.Split(JpegXlStreamCases.ChannelProperty, 0),
            JpegXlTestNode.Split(property.Property, property.Threshold),
            JpegXlTestNode.Leaf(0),
            JpegXlTestNode.Leaf(0),
            new(0, 0, 0, 1, 0),
        ];
        uint[] red = [RedSample, 0x12, 0x0E, PlusOne];
        uint[][] channels = [red, Constant(TwoByTwo, PlusFive), Constant(TwoByTwo, PlusFive), Constant(TwoByTwo, PlusFive)];
        var group = new JpegXlTestGroup(new(Square, Square), tree, channels);
        var pixels = Decode(group, cancellationToken);
        await Assert.That(Plane(pixels, 1).SequenceEqual(property.Plane)).IsTrue();
    }

    /// <summary>Predicts with the weighted predictor and custom parameters.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_WeightedPredictorWithCustomParameters_ReturnsTheImage(CancellationToken cancellationToken)
    {
        var group = new JpegXlTestGroup(new(Square, Square), [JpegXlTestNode.Leaf(WeightedPredictor)], Channels(TwoByTwo, PlusOne)) { WeightParameters = WriteCustomWeights };
        var pixels = Decode(group, cancellationToken);
        await Assert.That(pixels[0]).IsEqualTo((byte)1);
    }

    /// <summary>Undoes a reversible colour transform.</summary>
    /// <param name="transform">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(typeof(JpegXlStreamCases), nameof(JpegXlStreamCases.ColourTransforms))]
    public async Task Decode_ColourTransform_RestoresTheChannels(JpegXlTransformCase transform, CancellationToken cancellationToken)
    {
        uint[][] channels = [[Pack(transform.Coded[0])], [Pack(transform.Coded[1])], [Pack(transform.Coded[Square])], [Pack(1)]];
        var group = new JpegXlTestGroup(new(1, 1), [JpegXlTestNode.Leaf(0)], channels) { Transforms = bits => JpegXlStreamCases.WriteColourTransform(bits, 0, transform.Variant) };
        var pixels = Decode(group, cancellationToken);
        await Assert.That(pixels.AsSpan(0, transform.Restored.Length).SequenceEqual(transform.Restored)).IsTrue();
    }

    /// <summary>Looks colours up in a palette, with indices past its end taken from the implicit palette.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_PaletteWithImplicitColours_RestoresTheColours(CancellationToken cancellationToken)
    {
        uint[] table = [Pack(0x09), Pack(0x09), Pack(0x09)];
        uint[] indices = [Pack(0), Pack(1), Pack(0x05), Pack(0x41), Pack(0x46)];
        uint[][] channels = [table, indices, Constant(indices.Length, Pack(Opaque))];
        var group = new JpegXlTestGroup(new(indices.Length, 1), [JpegXlTestNode.Leaf(0)], channels) { ChannelCount = Wide, Transforms = PaletteOf(1, 1) };
        var pixels = Decode(group, cancellationToken);
        byte[] expected = [0x09, 0x09, 0x09, 0xFF, 0x20, 0x20, 0x20, 0xFF, 0x20, 0x5F, 0x20, 0xFF, 0, 0, 0, 0xFF, 0, 0x3F, 0, 0xFF];
        await Assert.That(pixels.AsSpan(0, expected.Length).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Looks every colour up in the implicit palette when the table is empty.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_PaletteWithNoColours_UsesTheImplicitPalette(CancellationToken cancellationToken)
    {
        uint[] indices = [Pack(0), Pack(1)];
        uint[][] channels = [[], indices, Constant(indices.Length, Pack(Opaque))];
        var group = new JpegXlTestGroup(new(indices.Length, 1), [JpegXlTestNode.Leaf(0)], channels) { ChannelCount = Wide, Transforms = PaletteOf(1, 0) };
        var pixels = Decode(group, cancellationToken);
        byte[] expected = [0x20, 0x20, 0x20, 0xFF, 0x5F, 0x20, 0x20, 0xFF];
        await Assert.That(pixels.AsSpan(0, expected.Length).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Looks up four-component palette entries, taking the channel count from the longer selectors.</summary>
    /// <param name="selector">The channel count selector.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0x02)]
    [Arguments(0x03)]
    public async Task Decode_PaletteOfWholePixels_RestoresThePixels(uint selector, CancellationToken cancellationToken)
    {
        uint[] table = [Pack(1), Pack(0x02), Pack(0x03), Pack(0x04), Pack(0x05), Pack(0x06), Pack(0x07), Pack(0x08)];
        uint[] indices = [Pack(1), Pack(0)];
        uint[][] channels = [table, indices];
        var group = new JpegXlTestGroup(new(indices.Length, 1), [JpegXlTestNode.Leaf(0)], channels) { ChannelCount = Square, Transforms = PaletteOf(selector, Square) };
        var pixels = Decode(group, cancellationToken);
        byte[] expected = [0x02, 0x04, 0x06, 0x08, 1, 0x03, 0x05, 0x07];
        await Assert.That(pixels.AsSpan(0, expected.Length).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects a negative palette index, which would need delta palettes.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_PaletteWithNegativeIndex_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        uint[] table = [Pack(0x09), Pack(0x09), Pack(0x09)];
        uint[][] channels = [table, [Pack(-1)], [Pack(Opaque)]];
        var group = new JpegXlTestGroup(new(1, 1), [JpegXlTestNode.Leaf(0)], channels) { ChannelCount = Wide, Transforms = PaletteOf(1, 1) };
        await Assert.That(() => Decode(group, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Skips the palette meta channel when a tree property looks at earlier channels of the same size.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="colours">The number of palette colours.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0x03, 1, 1)]
    [Arguments(0x02, 0x03, 0x02)]
    public async Task Decode_PreviousChannelPropertyWithPalette_SkipsTheMetaChannel(int width, int height, uint colours, CancellationToken cancellationToken)
    {
        const uint SecondPreviousChannel = 0x14;
        JpegXlTestNode[] tree = [JpegXlTestNode.Split(SecondPreviousChannel, 0), JpegXlTestNode.Leaf(0), JpegXlTestNode.Leaf(0)];
        var samples = width * height;
        uint[][] channels = [Constant((int)colours * Wide, Pack(0)), Constant(samples, Pack(0)), Constant(samples, Pack(Opaque))];
        var group = new JpegXlTestGroup(new(width, height), tree, channels) { ChannelCount = Wide, Transforms = PaletteOf(1, colours) };
        var pixels = Decode(group, cancellationToken);
        await Assert.That(Plane(pixels, Wide).All(static alpha => alpha == Opaque)).IsTrue();
    }

    /// <summary>Rejects reconstructed samples that do not fit a byte, in both the vector and the scalar packing.</summary>
    /// <param name="width">The image width, one for the scalar tail and wide for whole vectors.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(0x40)]
    public async Task Decode_SampleOutsideByteRange_ThrowsInvalidData(int width, CancellationToken cancellationToken)
    {
        var group = new JpegXlTestGroup(new(width, 1), [JpegXlTestNode.Leaf(0)], Channels(width, OversizedSample));
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a split on a property number past the last one a tree can name.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_PropertyPastTheLast_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        JpegXlTestNode[] tree = [JpegXlTestNode.Split(LastProperty, 0), JpegXlTestNode.Leaf(0), JpegXlTestNode.Leaf(0)];
        var group = new JpegXlTestGroup(new(1, 1), tree, Channels(1, PlusOne)) { TreeLog = PropertyTreeLog };
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a leaf whose multiplier fields cannot form a multiplier.</summary>
    /// <param name="log">The multiplier exponent token.</param>
    /// <param name="multiplierBits">The multiplier bits token.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0x1FU, 0U)]
    [Arguments(0x1EU, 1U)]
    public async Task Decode_InvalidLeafMultiplier_ThrowsInvalidData(uint log, uint multiplierBits, CancellationToken cancellationToken)
    {
        var group = new JpegXlTestGroup(new(1, 1), [new(0, 0, 0, log, multiplierBits)], Channels(1, PlusOne));
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a sample whose magnitude is past the supported range.</summary>
    /// <param name="residual">The residual token, positive or negative.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(PlusOne)]
    [Arguments(MinusOne)]
    public async Task Decode_SampleOutOfRange_ThrowsInvalidData(uint residual, CancellationToken cancellationToken)
    {
        var group = new JpegXlTestGroup(new(1, 1), [new(0, 0, 0, LargeMultiplierLog, 0)], Channels(1, residual));
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects transform lists the decoder does not support.</summary>
    /// <param name="transform">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(typeof(JpegXlStreamCases), nameof(JpegXlStreamCases.UnsupportedTransforms))]
    public async Task Decode_UnsupportedTransforms_ThrowsNotSupported(JpegXlStreamCase transform, CancellationToken cancellationToken)
    {
        var group = Plain(transform.Transforms);
        await Assert.That(() => Decode(group, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects transforms the stream cannot describe.</summary>
    /// <param name="transform">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(typeof(JpegXlStreamCases), nameof(JpegXlStreamCases.InvalidTransforms))]
    public async Task Decode_InvalidTransforms_ThrowsInvalidData(JpegXlStreamCase transform, CancellationToken cancellationToken)
    {
        var group = Plain(transform.Transforms);
        await Assert.That(() => Decode(group, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Writes custom weighted predictor parameters, each with the value one.</summary>
    /// <param name="bits">The writer.</param>
    private static void WriteCustomWeights(JpegXlTestBits bits)
    {
        const int CoefficientBits = 0x05;
        const int WeightBits = 0x04;
        const int CoefficientCount = 0x07;
        const int ParameterCount = 0x0B;
        bits.Write(0, 1);
        for (var index = 0; index < ParameterCount; index++)
        {
            bits.Write(1, index < CoefficientCount ? CoefficientBits : WeightBits);
        }
    }

    /// <summary>Gets the writer of a palette transform list.</summary>
    /// <param name="selector">The channel count selector.</param>
    /// <param name="colours">The number of explicit colours.</param>
    /// <returns>The writer.</returns>
    private static Action<JpegXlTestBits> PaletteOf(uint selector, uint colours) => bits => JpegXlStreamCases.WritePalette(bits, selector, colours);

    /// <summary>Gets a group with one zero-predictor leaf and the given transform list.</summary>
    /// <param name="transforms">The writer of the transform list.</param>
    /// <returns>The group.</returns>
    private static JpegXlTestGroup Plain(Action<JpegXlTestBits> transforms) => new(new(1, 1), [JpegXlTestNode.Leaf(0)], Channels(1, PlusOne)) { Transforms = transforms };

    /// <summary>Packs a signed residual into its token.</summary>
    /// <param name="value">The residual.</param>
    /// <returns>The token.</returns>
    private static uint Pack(int value) => (uint)((value << 1) ^ (value >> 0x1F));

    /// <summary>Gets a token repeated for each sample of a channel.</summary>
    /// <param name="count">The number of samples.</param>
    /// <param name="token">The token.</param>
    /// <returns>The tokens.</returns>
    private static uint[] Constant(int count, uint token) => [.. Enumerable.Repeat(token, count)];

    /// <summary>Gets the same tokens for each of the four channels.</summary>
    /// <param name="count">The number of samples per channel.</param>
    /// <param name="token">The token.</param>
    /// <returns>The channels.</returns>
    private static uint[][] Channels(int count, uint token) => [Constant(count, token), Constant(count, token), Constant(count, token), Constant(count, token)];

    /// <summary>Decodes a built group to packed pixels.</summary>
    /// <param name="group">The group.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pixels.</returns>
    private static byte[] Decode(JpegXlTestGroup group, CancellationToken cancellationToken)
    {
        var pixels = new byte[group.Size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(group.Build(), pixels, cancellationToken);
        return pixels;
    }

    /// <summary>Gets one channel of the packed pixels.</summary>
    /// <param name="pixels">The packed pixels.</param>
    /// <param name="channel">The channel index.</param>
    /// <returns>The samples of the channel.</returns>
    private static byte[] Plane(byte[] pixels, int channel)
    {
        var plane = new byte[pixels.Length / ImageSize.PixelBytes];
        for (var index = 0; index < plane.Length; index++)
        {
            plane[index] = pixels[(index * ImageSize.PixelBytes) + channel];
        }

        return plane;
    }
}
