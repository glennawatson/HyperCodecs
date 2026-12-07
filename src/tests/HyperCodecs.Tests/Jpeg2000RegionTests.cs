// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using TUnit.Assertions.Enums;

namespace HyperCodecs.Tests;

/// <summary>Checks the Part 1 Maxshift cutoff, reconstruction, and marker scopes.</summary>
public sealed class Jpeg2000RegionTests
{
    /// <summary>A shift that separates small background samples from shifted foreground samples.</summary>
    private const byte Shift = 4;

    /// <summary>The length of an RGN segment including the marker.</summary>
    private const int RegionMarkerBytes = 7;

    /// <summary>Checks the SIMD body and scalar tail with positive and negative samples in both classes.</summary>
    /// <param name="layered">Whether the codeword spans two quality layers.</param>
    /// <param name="lossy">Whether to use midpoint reconstruction.</param>
    /// <param name="cancellationToken">Cancels building and decoding the codestream.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task Decode_MixedRegionAndBackground_RestoresEachMagnitude(bool layered, bool lossy, CancellationToken cancellationToken)
    {
        byte[] values = [160, 80, 131, 125, 128, 144, 112, 137, 96];
        var size = new ImageSize(values.Length, 1);
        var source = Jpeg2000RegionInput.Build(values, size, Shift, layered, cancellationToken);
        const byte Expounded = 2;
        var encoded = lossy ? Jpeg2000IrreversibleInput.Build(source, Expounded, cancellationToken) : source;
        var actual = new byte[size.RgbaByteCount];
        var decoded = ImageDecoders.Decode(encoded, actual, cancellationToken);
        var expected = Expected(values, Shift, lossy);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(actual).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Checks that large shift values do not wrap the bit-plane count or the tag trees.</summary>
    /// <param name="cancellationToken">Cancels building and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_Shift255AcrossLayers_RestoresMagnitude(CancellationToken cancellationToken)
    {
        var data = Jpeg2000RegionInput.BuildWide(cancellationToken);
        var actual = new byte[ImageSize.PixelBytes];
        _ = ImageDecoders.Decode(data, actual, cancellationToken);
        await Assert.That(Convert.ToHexString(actual)).IsEqualTo("818181FF");
    }

    /// <summary>Checks the full zero-plane count when a wide shift marks no coefficient in a block.</summary>
    /// <param name="cancellationToken">Cancels building and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_WideShiftWithOnlyBackground_PreservesSamples(CancellationToken cancellationToken)
    {
        byte[] values = [124, 127, 135];
        var size = new ImageSize(values.Length, 1);
        var source = Jpeg2000RegionInput.Build(values, size, byte.MaxValue, false, cancellationToken);
        var actual = new byte[size.RgbaByteCount];
        _ = ImageDecoders.Decode(source, actual, cancellationToken);
        await Assert.That(actual).IsEquivalentTo(Expected(values, byte.MaxValue, false), CollectionOrdering.Matching);
    }

    /// <summary>Checks that a local zero shift overrides only the named component.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Inherit_ZeroOverride_PreservesOtherComponents()
    {
        const int Components = Jpeg2000Header.MaxNativeComponents;
        const byte Last = Components - 1;
        const byte Previous = Last - 1;
        var defaults = default(Jpeg2000RegionShifts).Add([Previous, 0, Shift], Components).Add([Last, 0, byte.MaxValue], Components);
        var local = default(Jpeg2000RegionShifts).Add([Last, 0, 0], Components);
        var effective = local.Inherit(defaults);
        await Assert.That(defaults.NeedsWideTrees).IsTrue();
        await Assert.That(effective.NeedsWideTrees).IsFalse();
        await Assert.That(effective.Get(Last)).IsEqualTo(0);
        await Assert.That(effective.Get(Previous)).IsEqualTo((int)Shift);
        await Assert.That(() => effective.Add([Last, 0, Shift], Components)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the actual tile header override wins over the main header's shift.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_FirstTilePartRegionOverride_UsesTileShift(CancellationToken cancellationToken)
    {
        byte[] values = [160, 80, 131, 125];
        var size = new ImageSize(values.Length, 1);
        var encoded = Jpeg2000RegionInput.Build(values, size, Shift, false, cancellationToken);
        var layout = Jpeg2000Header.ReadSize(encoded);
        var tile = Jpeg2000Header.ReadMainHeader(encoded, layout, cancellationToken).FirstTile;
        const int SotBytes = 12;
        const int PsotOffset = 6;
        const byte DifferentShift = 8;
        var local = tile + SotBytes;
        var source = new byte[encoded.Length + RegionMarkerBytes];
        encoded.AsSpan(0, local).CopyTo(source);
        encoded.AsSpan(tile - RegionMarkerBytes, RegionMarkerBytes).CopyTo(source.AsSpan(local));
        encoded.AsSpan(local).CopyTo(source.AsSpan(local + RegionMarkerBytes));
        source[tile - 1] = DifferentShift;
        var length = BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(tile + PsotOffset));
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(tile + PsotOffset), length + RegionMarkerBytes);

        var output = new byte[size.RgbaByteCount];
        _ = ImageDecoders.Decode(source, output, cancellationToken);
        await Assert.That(output).IsEquivalentTo(Expected(values, Shift, false), CollectionOrdering.Matching);
    }

    /// <summary>Rejects ambiguous or reserved component region markers.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Add_DuplicateOrReservedRegion_ThrowsInvalidData()
    {
        const int Components = 1;
        var shifts = default(Jpeg2000RegionShifts).Add([0, 0, Shift], Components);
        await Assert.That(() => shifts.Add([0, 0, 0], Components)).Throws<InvalidDataException>();
        await Assert.That(static () => default(Jpeg2000RegionShifts).Add([0, 1, Shift], Components)).Throws<InvalidDataException>();
        await Assert.That(static () => default(Jpeg2000RegionShifts).Add([1, 0, Shift], Components)).Throws<InvalidDataException>();
    }

    /// <summary>Checks generated signed samples against the magnitude cutoff of T.800 H.1.</summary>
    /// <param name="cancellationToken">Cancels each generated case.</param>
    [Test]
    public void Decode_GeneratedRegionCutoffs_MatchesSignedScalarReference(CancellationToken cancellationToken)
    {
        const int Cases = 96;
        const int MaxWidth = 33;
        const byte Centre = 128;
        Gen.Int[1, MaxWidth].SelectMany(static width => Gen.Byte.Array[width])
            .Sample(
                values =>
                {
                    values[0] = values[0] == Centre ? (byte)(Centre + 1) : values[0];
                    var size = new ImageSize(values.Length, 1);
                    var source = Jpeg2000RegionInput.Build(values, size, Shift, false, cancellationToken);
                    var pixels = new byte[size.RgbaByteCount];
                    _ = ImageDecoders.Decode(source, pixels, cancellationToken);
                    return pixels.AsSpan().SequenceEqual(Expected(values, Shift, false));
                },
                iter: Cases,
                threads: 1);
    }

    /// <summary>Computes packed output with a scalar magnitude and midpoint rule.</summary>
    /// <param name="values">The biased coded values.</param>
    /// <param name="shift">The region cutoff in bits.</param>
    /// <param name="lossy">Whether to include the quantization midpoint.</param>
    /// <returns>The expected packed pixels.</returns>
    private static byte[] Expected(ReadOnlySpan<byte> values, int shift, bool lossy)
    {
        const int Centre = 128;
        const int Blue = 2;
        const int Alpha = 3;
        const float Half = 0.5F;
        var pixels = new byte[values.Length * ImageSize.PixelBytes];
        for (var index = 0; index < values.Length; index++)
        {
            var signed = values[index] - Centre;
            var magnitude = Math.Abs(signed);
            var coefficient = Math.Sign(signed) * (shift >= Jpeg2000SamplePrecision.ByteBits || magnitude < (1 << shift) ? magnitude : magnitude >> shift);
            var sample = (byte)Math.Clamp((int)MathF.Round(coefficient + (lossy ? Math.Sign(coefficient) * Half : 0)) + Centre, 0, byte.MaxValue);
            var pixel = index * ImageSize.PixelBytes;
            pixels[pixel] = sample;
            pixels[pixel + 1] = sample;
            pixels[pixel + Blue] = sample;
            pixels[pixel + Alpha] = byte.MaxValue;
        }

        return pixels;
    }
}
