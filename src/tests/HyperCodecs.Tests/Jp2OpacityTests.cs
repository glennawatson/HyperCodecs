// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks direct JP2 colour and opacity associations (T.800 I.5.3.6).</summary>
public sealed class Jp2OpacityTests
{
    /// <summary>The released grayscale codestream used to build two-component images.</summary>
    private const string Gray = "image-jpeg2000.j2k";

    /// <summary>The released straight-alpha JP2 fixture.</summary>
    private const string RedGreenBlueAlpha = "image-jpeg2000-alpha.jp2";

    /// <summary>The packed alpha byte offset.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The packed blue byte offset.</summary>
    private const int BlueOffset = 2;

    /// <summary>The value produced by level-shifting an empty eight-bit component.</summary>
    private const byte Midpoint = 128;

    /// <summary>Checks grayscale opacity in an arbitrary component order, including the empty-tile fast path.</summary>
    /// <param name="empty">Whether to omit the colour coefficients as well.</param>
    /// <param name="premultiplied">Whether the stored colours need unpremultiplication.</param>
    /// <param name="token">Cancels asset loading and decoding.</param>
    /// <returns>A task that completes when the packed pixels match.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Decode_GrayscaleWithOpacityReadsBothComponents(bool empty, bool premultiplied, CancellationToken token)
    {
        var source = await FixtureAsync(Gray, token);
        var grayscale = ImageDecoders.Load(source, token);
        var encoded = Jp2OpacityInput.BuildGray(source, empty, premultiplied, token);
        var decoded = ImageDecoders.Load(encoded, token);
        await Assert.That(decoded.Size).IsEqualTo(grayscale.Size);
        await Assert.That(MatchesGray(decoded.Pixels.Span, grayscale.Pixels.Span, empty, premultiplied)).IsTrue();
    }

    /// <summary>Checks that CDEF colour associations, not record order, determine packed channel order.</summary>
    /// <param name="token">Cancels asset loading and decoding.</param>
    /// <returns>A task that completes after testing every packed pixel.</returns>
    [Test]
    public async Task Decode_ExchangedColourAssociationsSwapRedAndBlue(CancellationToken token)
    {
        var source = await FixtureAsync(RedGreenBlueAlpha, token);
        var ordinary = ImageDecoders.Load(source, token);
        const ushort Red = 1;
        const ushort Blue = 3;
        var first = Jp2OpacityInput.FindFirstDefinition(source);
        var red = first + Jp2OpacityInput.AssociationOffset;
        var blue = red + (BlueOffset * Jp2OpacityInput.DefinitionBytes);
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(red), Blue);
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(blue), Red);
        var remapped = ImageDecoders.Load(source, token);
        await Assert.That(MatchesSwap(ordinary.Pixels.Span, remapped.Pixels.Span)).IsTrue();
    }

    /// <summary>Accepts one opacity component associated separately with each RGB colour.</summary>
    /// <param name="token">Cancels channel validation.</param>
    /// <returns>A task that completes after checking the effective channel map.</returns>
    [Test]
    public async Task ChannelDefinitions_SingleOpacityMayBeListedForEachColour(CancellationToken token)
    {
        const int Components = 4;
        var definition = Convert.FromHexString("0006000000000001000100000002000200000003000300010001000300010002000300010003");
        var channels = Jp2ChannelDefinition.Read(definition, Jpeg2000Header.ColorComponents, Components, token);
        await Assert.That(channels).IsEqualTo(new(Components, 0, 1, BlueOffset, Components, false));
    }

    /// <summary>Rejects incomplete tables, missing or duplicated colours, and reserved types.</summary>
    /// <param name="records">A malformed CDEF payload in hexadecimal.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task that completes when the table is rejected.</returns>
    [Test]
    [Arguments("00")]
    [Arguments("0000")]
    [Arguments("0001")]
    [Arguments("0001000000000001")]
    [Arguments("000200000000FFFF000100010000")]
    [Arguments("0002000000000001000100000001")]
    [Arguments("0001000000030000")]
    public async Task ChannelDefinitions_RejectsMalformedTable(string records, CancellationToken token)
    {
        const int Components = 2;
        var definition = Convert.FromHexString(records);
        await Assert.That(() => Jp2ChannelDefinition.Read(definition, 1, Components, token)).Throws<InvalidDataException>();
    }

    /// <summary>Ignores undefined and unassociated channels when packing grayscale.</summary>
    /// <param name="records">A full CDEF payload in hexadecimal.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task that completes after checking the output mapping.</returns>
    [Test]
    [Arguments("0002000000000001000100000000")]
    [Arguments("000200000000000100010001FFFF")]
    [Arguments("000200000000000100010002FFFF")]
    [Arguments("00020000000000010001FFFFFFFF")]
    public async Task ChannelDefinitions_UnassociatedChannelDoesNotBecomeOpacity(string records, CancellationToken token)
    {
        const int Components = 2;
        var channels = Jp2ChannelDefinition.Read(Convert.FromHexString(records), 1, Components, token);
        await Assert.That(channels).IsEqualTo(new(Components, 0, 0, 0, 0, false));
    }

    /// <summary>Rejects exclusive definitions that cannot be reduced to a single opacity.</summary>
    /// <param name="records">A complete CDEF payload in hexadecimal.</param>
    /// <param name="components">The number of channels declared in the image header.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task that completes when the unsupported table is rejected.</returns>
    [Test]
    [Arguments("0003000000000001000100010000000200010000", 3)]
    [Arguments("0003000000000001000100010000000100020000", 2)]
    public async Task ChannelDefinitions_ConflictingOpacityIsNotRepresented(string records, int components, CancellationToken token)
    {
        var definition = Convert.FromHexString(records);
        await Assert.That(() => Jp2ChannelDefinition.Read(definition, 1, components, token)).Throws<NotSupportedException>();
    }

    /// <summary>Preserves opaque float samples and clears colours when premultiplied opacity is zero.</summary>
    /// <returns>A task that completes after checking the vector block and the remaining pixels.</returns>
    [Test]
    public async Task OpacityRow_FullyOpaqueVectorAndTransparentTailMatchStraightPixels()
    {
        const float Opaque = byte.MaxValue - Midpoint;
        const float Transparent = -Midpoint;
        const uint Colour = 0xFF123456;
        var native = Jpeg2000Pixels.Native(Colour);
        uint[] pixels = [native, native, native, native, native, native];
        Jpeg2000Opacity.MergeRow([Opaque, Opaque, Opaque, Opaque, Transparent, Opaque], pixels, true);
        ReadOnlySpan<uint> expected = [native, native, native, native, 0, native];
        await Assert.That(expected.SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Rejects an index outside IHDR and rejects opacity that RGBA8 cannot represent.</summary>
    /// <param name="invalidComponent">Whether the bad value is the component index rather than its coverage.</param>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after verifying the input is rejected.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_UnsupportedOrMalformedOpacityIsNotGuessed(bool invalidComponent, CancellationToken token)
    {
        var source = await FixtureAsync(RedGreenBlueAlpha, token);
        var opacity = Jp2OpacityInput.FindOpacity(source);
        if (invalidComponent)
        {
            BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(opacity), ushort.MaxValue);
            await Assert.That(() => ImageDecoders.Load(source, token)).Throws<InvalidDataException>();
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(opacity + Jp2OpacityInput.AssociationOffset), 1);
            await Assert.That(() => ImageDecoders.Load(source, token)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Does not infer alpha from an unlabelled fourth component in a raw codestream.</summary>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after verifying the raw codestream is rejected.</returns>
    [Test]
    public async Task Decode_WithoutJp2MetadataRejectsUnlabelledComponents(CancellationToken token)
    {
        var source = await FixtureAsync(RedGreenBlueAlpha, token);
        var codestream = Jp2Boxes.GetCodestream(source, token).ToArray();
        await Assert.That(() => ImageDecoders.Load(codestream, token)).Throws<NotSupportedException>();
    }

    /// <summary>Mutates the CDEF table without changing the output dimensions.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after checking the guarded destination for every mutation.</returns>
    [Test]
    public async Task Decode_MutatedChannelDefinitionsStayWithinOutput(CancellationToken token)
    {
        const int Trials = 160;
        var source = await FixtureAsync(RedGreenBlueAlpha, token);
        var first = Jp2OpacityInput.FindFirstDefinition(source);
        var count = BinaryPrimitives.ReadUInt16BigEndian(source.AsSpan(first - sizeof(ushort)));
        Jpeg2000HeaderMutations.Check(source, Gen.Int[first - sizeof(ushort), first + (count * Jp2OpacityInput.DefinitionBytes) - 1], Trials, token);
    }

    /// <summary>Compares grayscale channels with independently decoded values and the known opacity.</summary>
    /// <param name="result">The decoded JP2 pixels.</param>
    /// <param name="reference">The grayscale source decoded without alpha.</param>
    /// <param name="empty">Whether the stored colour plane was empty.</param>
    /// <param name="premultiplied">Whether to undo colour premultiplication.</param>
    /// <returns>Whether each pixel is correct.</returns>
    private static bool MatchesGray(ReadOnlySpan<byte> result, ReadOnlySpan<byte> reference, bool empty, bool premultiplied)
    {
        for (var offset = 0; offset < result.Length; offset += ImageSize.PixelBytes)
        {
            var colour = empty ? Midpoint : reference[offset];
            var sample = premultiplied ? Math.Min(byte.MaxValue, ((colour * byte.MaxValue) + (Midpoint / sizeof(ushort))) / Midpoint) : colour;
            if (!result.Slice(offset, ImageSize.PixelBytes).SequenceEqual([(byte)sample, (byte)sample, (byte)sample, Midpoint]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks that only the red and blue byte positions were exchanged.</summary>
    /// <param name="source">The ordinary ordered image.</param>
    /// <param name="result">The image decoded using the exchanged channel associations.</param>
    /// <returns>Whether all four bytes of each pixel agree.</returns>
    private static bool MatchesSwap(ReadOnlySpan<byte> source, ReadOnlySpan<byte> result)
    {
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            if (!result.Slice(offset, ImageSize.PixelBytes).SequenceEqual([source[offset + BlueOffset], source[offset + 1], source[offset], source[offset + AlphaOffset]]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Loads one of the published JP2 test assets.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <param name="token">Cancels loading.</param>
    /// <returns>The fixture bytes.</returns>
    private static Task<byte[]> FixtureAsync(string name, CancellationToken token) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", name), token);
}
