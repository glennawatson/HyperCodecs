// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Part 2 marker framing, tile scope and decoded JPX precision.</summary>
public sealed class Jpeg2000NonlinearEncodingTests
{
    /// <summary>The type-zero marker for component zero.</summary>
    private static readonly ReadOnlyMemory<byte> DisableFirstComponent = new byte[] { 0x00, 0x00, 0x07, 0x00 };

    /// <summary>The signed 38-bit sign-magnitude marker for all components.</summary>
    private static readonly ReadOnlyMemory<byte> WideSignMagnitude = new byte[] { 0xFF, 0xFF, 0xA5, 0x03 };

    /// <summary>Selects no transform for a component that no header addresses.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Take_ComponentWithoutATransform_IsInactive()
    {
        var scope = new Jpeg2000NonlinearEncodingScope([], [], []);

        await Assert.That(scope.Take(0).IsActive).IsFalse();
    }

    /// <summary>Checks all four precedence levels and that marker sizes do not change the packets.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedCodestream_UnorderedTransforms_ResolveByHeaderScope(CancellationToken token)
    {
        const int Width = 4;
        const int SecondTile = 1;
        const int ThirdTile = 2;
        const int MainHeader = -1;
        var size = new ImageSize(Width, 1);
        var layout = new Jpeg2000PackedLayout(size, 1, Jpeg2000SamplePrecision.ByteBits);
        ReadOnlySpan<byte> input = [0x40, 0x40, 0x40, 0x40];
        var settings = Jpeg2000EncodingOptions.Default with { TileSize = new(1, 1) };
        var untransformed = Jpeg2000NonlinearInput.EncodeGray(input, size, settings, token);
        byte[] mainComponent = [0x00, 0x00, .. Jpeg2000NonlinearInput.SquareRoot[sizeof(ushort)..]];
        byte[] tileComponent = [0x00, 0x00, .. Jpeg2000NonlinearInput.Invert[sizeof(ushort)..]];
        byte[] disable = [0xFF, 0xFF, 0x07, 0x00];
        var options = settings with
        {
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[]
            {
                new(ThirdTile, tileComponent), new(MainHeader, disable), new(SecondTile, disable),
                new(MainHeader, mainComponent), new(ThirdTile, disable),
            },
        };

        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(input, layout, options, encoded, token);
        var reference = Jpeg2000NonlinearInput.WithMain(untransformed, disable);
        reference = Jpeg2000NonlinearInput.WithMain(reference, mainComponent);
        reference = Jpeg2000NonlinearInput.WithTile(reference, disable, SecondTile);
        reference = Jpeg2000NonlinearInput.WithTile(reference, disable, ThirdTile);
        reference = Jpeg2000NonlinearInput.WithTile(reference, tileComponent, ThirdTile);
        var decodesExactly = encoded.WrittenSpan.IndexOf(mainComponent) >= 0 && DecodeEquals(encoded.WrittenSpan, reference, token);
        await Assert.That(decodesExactly).IsTrue();
    }

    /// <summary>Checks precision and feature declaration in JPX separately from the coded sample width.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJpx_WideLookup_DeclaresRenderedPrecision(CancellationToken token)
    {
        const int Width = 2;
        const int Precision = Jpeg2000SamplePrecision.MaximumDeclaredBits;
        const ushort BaselinePartTwo = 72;
        const int FirstRequirementOffset = sizeof(uint) + 1;
        const int HeaderPrecisionOffset = (sizeof(uint) * 2) + sizeof(ushort);
        const int SizePrecisionOffset = 42;
        var size = new ImageSize(Width, 1);
        var options = Jpeg2000EncodingOptions.Default with { NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(-1, Jpeg2000NonlinearInput.Wide.ToArray()) } };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default);
        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx([0, byte.MaxValue], new(size, 1, Jpeg2000SamplePrecision.ByteBits), options, file, encoded, token);
        var bytes = encoded.WrittenSpan;
        var requirements = bytes[(bytes.IndexOf("rreq"u8) + sizeof(uint))..];
        var header = bytes[(bytes.IndexOf("ihdr"u8) + sizeof(uint))..];
        var codestream = bytes[(bytes.IndexOf("jp2c"u8) + sizeof(uint))..];
        var feature = BinaryPrimitives.ReadUInt16BigEndian(requirements[FirstRequirementOffset..]);
        var renderedBits = header[HeaderPrecisionOffset] + 1;
        var codedBits = codestream[SizePrecisionOffset] + 1;
        Span<long> samples = stackalloc long[Width];
        _ = Jpeg2000Decoder.DecodeWidePlanar(bytes, samples, token);
        var decoded = samples.SequenceEqual([0L, (1L << Precision) - 1]);
        await Assert.That(feature).IsEqualTo(BaselinePartTwo);
        await Assert.That(renderedBits).IsEqualTo(Precision);
        await Assert.That(codedBits).IsEqualTo(Jpeg2000SamplePrecision.ByteBits);
        await Assert.That(decoded).IsTrue();
    }

    /// <summary>Checks both the RGBA and native entry points reject Annex K in JP2 before writing.</summary>
    /// <param name="packed">Whether to use the native packed entry point rather than the RGBA entry point.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodeJp2_NonlinearTransform_RejectsBeforeWriting(bool packed, CancellationToken token)
    {
        var options = Jpeg2000EncodingOptions.Default with { NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(-1, Jpeg2000NonlinearInput.SquareRoot.ToArray()) } };
        var encoded = new ArrayBufferWriter<byte>();
        var action = () => EncodeJp2(packed, options, encoded, token);
        await Assert.That(action).Throws<ArgumentOutOfRangeException>();
        await Assert.That(encoded.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks same-scope duplicates and references outside the tile and component grids.</summary>
    /// <param name="tile">The tile in the second transform.</param>
    /// <param name="component">The component in the second transform.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1, 0)]
    [Arguments(1, 0)]
    [Arguments(0, 1)]
    public async Task EncodePackedCodestream_InvalidSelector_RejectsBeforeWriting(int tile, int component, CancellationToken token)
    {
        var options = Jpeg2000EncodingOptions.Default with
        {
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(-1, DisableFirstComponent), new(tile, new byte[] { 0x00, (byte)component, 0x07, 0x00 }) },
        };

        var encoded = new ArrayBufferWriter<byte>();
        var action = () => Jpeg2000Encoder.EncodePackedCodestream([0], new(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits), options, encoded, token);
        await Assert.That(action).Throws<ArgumentException>();
        await Assert.That(encoded.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks sign-magnitude encoding with native precision above 32 bits.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeWidePlanarCodestream_SignMagnitude_PreservesTheSignedRange(CancellationToken token)
    {
        const int Width = 4;
        const int Precision = Jpeg2000SamplePrecision.MaximumDeclaredBits;
        const long Magnitude = 1L << (Precision - 1);
        const long FirstCodedNegative = 1 - Magnitude;
        const long FirstDecodedNegative = -2;
        var size = new ImageSize(Width, 1);
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Precision, true));
        var options = Jpeg2000EncodingOptions.Default with
        {
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(-1, WideSignMagnitude) },
        };
        var encoded = new ArrayBufferWriter<byte>();

        // The minimum signed code would need 38 magnitude planes, beyond the Part 1 quantizer's 37-plane ceiling.
        Jpeg2000Encoder.EncodeWidePlanarCodestream([FirstCodedNegative, -1, 0, Magnitude - 1], size, [plane], options, encoded, token);
        Span<long> output = stackalloc long[Width];
        _ = Jpeg2000Decoder.DecodeWidePlanar(encoded.WrittenSpan, output, token);
        await Assert.That(output.SequenceEqual([FirstDecodedNegative, -Magnitude, 0, Magnitude - 1])).IsTrue();
    }

    /// <summary>Compares decoded native values against separately framed markers and the expected codes.</summary>
    /// <param name="actual">The encoder output.</param>
    /// <param name="reference">The output of the independent marker framer.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the sample codes and codestream lengths agree.</returns>
    private static bool DecodeEquals(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> reference, CancellationToken token)
    {
        const int Width = 4;
        Span<int> decoded = stackalloc int[Width];
        Span<int> expected = stackalloc int[Width];
        _ = Jpeg2000Decoder.DecodePlanar(actual, decoded, token);
        _ = Jpeg2000Decoder.DecodePlanar(reference, expected, token);
        const int InvertedQuarter = 16_319;
        ReadOnlySpan<byte> startTile = [0xFF, 0x90];
        var actualTiles = actual[actual.IndexOf(startTile)..];
        var referenceTiles = reference[reference.IndexOf(startTile)..];
        return actualTiles.SequenceEqual(referenceTiles) && decoded.SequenceEqual(expected) && decoded.SequenceEqual([0x80, 0x40, InvertedQuarter, 0x80]);
    }

    /// <summary>Calls one of the Part 1 entry points.</summary>
    /// <param name="packed">Whether to use packed grayscale instead of RGBA.</param>
    /// <param name="options">The encoding settings requesting a Part 2 transform.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void EncodeJp2(bool packed, in Jpeg2000EncodingOptions options, ArrayBufferWriter<byte> destination, CancellationToken token)
    {
        if (packed)
        {
            var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default);
            Jpeg2000Encoder.EncodePackedJp2([0], new(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits), options, file, destination, token);
            return;
        }

        Jpeg2000Encoder.EncodeJp2([0, 0, 0, byte.MaxValue], new(1, 1), options, destination, token);
    }
}
