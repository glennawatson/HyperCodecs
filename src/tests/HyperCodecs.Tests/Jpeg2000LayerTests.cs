// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Exercises the persistent state and byte ranges of JPEG 2000 quality layers.</summary>
public sealed class Jpeg2000LayerTests
{
    /// <summary>The released grayscale fixture used as a source of coded coefficients.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>The number of cases for each layer-header mutation test.</summary>
    private const int Trials = 160;

    /// <summary>Verifies that all the contributed passes reconstruct the original final image.</summary>
    /// <param name="order">The COD progression value.</param>
    /// <param name="firstLayer">How many empty layers precede the first contribution.</param>
    /// <param name="parts">Whether the continuation packet is in its own tile-part.</param>
    /// <param name="zeroLength">Whether the first contribution adds a pass but no bytes.</param>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after checking the final pixels.</returns>
    [Test]
    [Arguments(0, 0, false, false)]
    [Arguments(1, 1, true, false)]
    [Arguments(2, 144, false, false)]
    [Arguments(3, 257, true, true)]
    [Arguments(4, 65_533, true, false)]
    public async Task Decode_CombinesQualityLayers(int order, int firstLayer, bool parts, bool zeroLength, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000LayerInput.Build(original, new(firstLayer, (Jpeg2000Progression)order, parts, zeroLength), token);
        var expected = ImageDecoders.Load(original, token);
        var result = ImageDecoders.Load(sample.Data, token);
        await Assert.That(result.Size).IsEqualTo(expected.Size);
        await Assert.That(result.Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();
    }

    /// <summary>Checks a tag tree with internal nodes whose first inclusion layer exceeds one byte.</summary>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes after comparing the complete multi-block canvas.</returns>
    [Test]
    public async Task Decode_PreservesLateInclusionTreesAcrossLayers(CancellationToken token)
    {
        const int Width = 9;
        const int Height = 5;
        const int Layer = 259;
        var original = await ReadFixtureAsync(token);
        var grid = new ImageSize(Width, Height);
        var single = Jpeg2000MultiBlockInput.Build(original, grid, token);
        var layered = Jpeg2000MultiBlockInput.Build(original, grid, Layer, token);
        var expected = ImageDecoders.Load(single.Data, token);
        var result = ImageDecoders.Load(layered.Data, token);
        await Assert.That(result.Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();
    }

    /// <summary>Checks that a new component cannot inherit the preceding component's inclusion tree or Lblock.</summary>
    /// <param name="order">The code order signalled by COD.</param>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after verifying every packed pixel.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task Decode_KeepsComponentLayerHistoriesSeparate(int order, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var expected = ImageDecoders.Load(original, token);
        var encoded = Jpeg2000LayerInput.BuildColor(original, (Jpeg2000Progression)order, token);
        var actual = ImageDecoders.Load(encoded, token);

        await Assert.That(actual.Size).IsEqualTo(expected.Size);
        await Assert.That(MatchesColor(actual.Pixels.Span, expected.Pixels.Span)).IsTrue();
    }

    /// <summary>Rejects illegal zero layers and a count that cannot fit in the tile's available packets.</summary>
    /// <param name="count">The value to place in COD.</param>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes once the invalid count has been rejected.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(65_535)]
    public async Task Decode_RejectsAnImpossibleLayerCount(int count, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000LayerInput.Build(original, new(0, Jpeg2000Progression.LayerResolutionComponentPosition, UseTileParts: false, ZeroLengthFirst: false), token);
        BinaryPrimitives.WriteUInt16BigEndian(sample.Data.AsSpan(sample.Layers), (ushort)count);
        await Assert.That(() => ImageDecoders.Load(sample.Data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a length field wider than an integer when its excess bits are zero (T.800 B.10.7.1).</summary>
    /// <returns>A task that completes after checking the carried Lblock value.</returns>
    [Test]
    public async Task LengthField_AllowsLeadingZeroesPastMachineWordWidth()
    {
        const int UnaryIncrement = 32;
        const int BodyLength = 5;
        var bits = new Jpeg2000PacketHeaderWriter();
        for (var bit = 0; bit < UnaryIncrement; bit++)
        {
            bits.Write(1, 1);
        }

        bits.Write(0, 1);
        bits.Write(0, UnaryIncrement);
        bits.Write(BodyLength, Jpeg2000Packet.InitialLengthBits);
        var reader = new Jpeg2000PacketHeaderBits(bits.Complete());
        var lblock = Jpeg2000Packet.InitialLengthBits;
        var length = Jpeg2000Packet.ReadLength(ref reader, 1, ref lblock);
        await Assert.That(length).IsEqualTo(BodyLength);
        await Assert.That(lblock).IsEqualTo(Jpeg2000Packet.InitialLengthBits + UnaryIncrement);
    }

    /// <summary>Fuzzes both packet headers and the layer count without modifying the canvas dimensions.</summary>
    /// <param name="token">Cancels reading or fuzzing.</param>
    /// <returns>A task that completes after exercising the generated mutations.</returns>
    [Test]
    public async Task MutatedLayers_NeverWriteOutsideTheCanvas(CancellationToken token)
    {
        const int Prefix = 8;
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000LayerInput.Build(original, new(1, Jpeg2000Progression.PositionComponentResolutionLayer, UseTileParts: true, ZeroLengthFirst: false), token);
        var positions = Gen.OneOf(
            Gen.Int[sample.Layers, sample.Layers + 1],
            Gen.Int[sample.InitialPacket, sample.InitialPacket + Prefix - 1],
            Gen.Int[sample.RefinementPacket, sample.RefinementPacket + Prefix - 1]);
        Jpeg2000HeaderMutations.Check(sample.Data, positions, Trials, token);
    }

    /// <summary>Fuzzes the style, packet header and compressed bytes without modifying the canvas dimensions.</summary>
    /// <param name="token">Cancels reading or fuzzing.</param>
    /// <returns>A task that completes after exercising the generated mutations.</returns>
    [Test]
    public async Task MutatedStyles_NeverWriteOutsideTheCanvas(CancellationToken token)
    {
        const Jpeg2000BlockStyle Style = Jpeg2000BlockStyle.All & ~Jpeg2000BlockStyle.SegmentationSymbols;
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000LayerInput.BuildInitialPass(original, Style, token);
        var positions = Gen.OneOf(Gen.Const(sample.Style), Gen.Int[sample.Packet, sample.Data.Length - sizeof(ushort) - 1]);
        Jpeg2000HeaderMutations.Check(sample.Data, positions, Trials, token);
    }

    /// <summary>Checks the decoded channels against the grayscale source and the empty component midpoint.</summary>
    /// <param name="color">The decoded RGB image in RGBA byte order.</param>
    /// <param name="gray">The original grayscale pixels in RGBA byte order.</param>
    /// <returns>Whether each component has kept its own layer history.</returns>
    private static bool MatchesColor(ReadOnlySpan<byte> color, ReadOnlySpan<byte> gray)
    {
        const byte Midpoint = 0x80;
        const int PixelSize = 4;
        const int Blue = 2;
        const int Alpha = 3;
        for (var index = 0; index < gray.Length; index += PixelSize)
        {
            var expected = gray[index];
            if (color[index] != expected || color[index + 1] != expected || color[index + Blue] != Midpoint || color[index + Alpha] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the fixture from the published asset set.</summary>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The original codestream.</returns>
    private static Task<byte[]> ReadFixtureAsync(CancellationToken token) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture), token);
}
