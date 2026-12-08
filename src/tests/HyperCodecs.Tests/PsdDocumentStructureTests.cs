// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Psd;

namespace HyperCodecs.Tests;

/// <summary>Checks the header, resources, layer tags and compressed composite structure of Photoshop documents.</summary>
public sealed class PsdDocumentStructureTests
{
    /// <summary>The version of a PSD document.</summary>
    private const ushort Psd = 1;

    /// <summary>The version of a PSB document.</summary>
    private const ushort Psb = 2;

    /// <summary>The bits of a byte sample.</summary>
    private const ushort Byte = 8;

    /// <summary>The number of planes in a red-green-blue-alpha composite.</summary>
    private const ushort FourPlanes = 4;

    /// <summary>The number of planes in a red-green-blue composite.</summary>
    private const ushort ThreePlanes = 3;

    /// <summary>The offset of the version field.</summary>
    private const int VersionOffset = 4;

    /// <summary>The offset of the first reserved byte.</summary>
    private const int ReservedOffset = 6;

    /// <summary>The length of the fixed header.</summary>
    private const int HeaderLength = 26;

    /// <summary>The identifier of the version information resource.</summary>
    private const ushort VersionResource = 0x0421;

    /// <summary>The identifier of the alpha channel identifiers resource.</summary>
    private const ushort AlphaIdentifiers = 0x041D;

    /// <summary>The identifier of the transparency index resource.</summary>
    private const ushort TransparencyIndex = 0x0417;

    /// <summary>The key of the merged transparency tag.</summary>
    private const string Merged = "Mtrn";

    /// <summary>The key of the layer information tag.</summary>
    private const string LayerTag = "Layr";

    /// <summary>The signature of a standard tag.</summary>
    private const string Signature = "8BIM";

    /// <summary>The raw pixel whose matte is removed when merged transparency is declared.</summary>
    private static readonly byte[] MatteSample = [0xFF, 0x7F, 0xBF, 0x80];

    /// <summary>The decoded pixel of a mid-gray sample.</summary>
    private static readonly byte[] GrayPixel = [0x40, 0x40, 0x40, byte.MaxValue];

    /// <summary>The decoded pixel when the alpha plane is real.</summary>
    private static readonly byte[] RealAlpha = [0xFF, 0x7F, 0xBF, 0x80];

    /// <summary>The decoded pixel when the extra plane is ignored.</summary>
    private static readonly byte[] OpaqueAlpha = [0xFF, 0x7F, 0xBF, 0xFF];

    /// <summary>The decoded pixel when the matte is removed.</summary>
    private static readonly byte[] MatteRemoved = [0xFF, 0, 0x80, 0x80];

    /// <summary>The header layouts that are invalid data.</summary>
    private static readonly Dictionary<string, PsdFixtureLayout> InvalidLayouts = new(StringComparer.Ordinal)
    {
        ["zero-width"] = new(Psd, 0, 1, 1, Byte, PsdColor.Gray),
        ["zero-height"] = new(Psd, 1, 0, 1, Byte, PsdColor.Gray),
        ["wide-psd"] = new(Psd, 30_001, 1, 1, Byte, PsdColor.Gray),
        ["tall-psd"] = new(Psd, 1, 30_001, 1, Byte, PsdColor.Gray),
        ["wide-psb"] = new(Psb, 300_001, 1, 1, Byte, PsdColor.Gray),
        ["tall-psb"] = new(Psb, 1, 300_001, 1, Byte, PsdColor.Gray),
        ["colour-mode"] = new(Psd, 1, 1, 1, Byte, (PsdColor)5),
        ["depth"] = new(Psd, 1, 1, 1, 3, PsdColor.Gray),
        ["one-bit-gray"] = new(Psd, 1, 1, 1, 1, PsdColor.Gray),
        ["byte-bitmap"] = new(Psd, 1, 1, 1, Byte, PsdColor.Bitmap),
        ["word-bitmap"] = new(Psd, 1, 1, 1, 16, PsdColor.Bitmap),
        ["word-indexed"] = new(Psd, 1, 1, 1, 16, PsdColor.Indexed),
        ["float-ink"] = new(Psd, 1, 1, FourPlanes, 32, PsdColor.CyanMagentaYellowBlack),
        ["no-channels"] = new(Psd, 1, 1, 0, Byte, PsdColor.Gray),
        ["missing-plane"] = new(Psd, 1, 1, 2, Byte, PsdColor.RedGreenBlue),
        ["too-many-channels"] = new(Psd, 1, 1, 57, Byte, PsdColor.Gray),
    };

    /// <summary>Gets the channel identifier resources and their effects.</summary>
    /// <returns>The identifier bytes and expected pixels.</returns>
    public static IEnumerable<Func<(byte[] Identifiers, byte[] Expected)>> ChannelResources()
    {
        yield return static () => ([0, 0, 0, 1], OpaqueAlpha);
        yield return static () => ([0, 0, 0, 0], RealAlpha);
        yield return static () => ([], RealAlpha);
    }

    /// <summary>Gets the layer sections and the pixel each produces.</summary>
    /// <returns>The version, section bytes and expected pixel.</returns>
    public static IEnumerable<Func<(ushort Version, byte[] Layers, byte[] Expected)>> LayerSections()
    {
        yield return static () => (Psd, [], RealAlpha);
        yield return static () => (Psd, LayerInfo(Psd, 1), OpaqueAlpha);
        yield return static () => (Psd, LayerInfo(Psd, -1), MatteRemoved);
        yield return static () => (Psd, Join(Prefixed(Psd, []), GlobalMask()), RealAlpha);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask()), RealAlpha);
        yield return static () => (Psd, Join(LayerInfo(Psd, 1), GlobalMask()), OpaqueAlpha);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, Merged, [0, 0])), MatteRemoved);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, LayerTag, [0, 1])), OpaqueAlpha);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, LayerTag, [])), RealAlpha);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, "Mt16", [0, 0])), MatteRemoved);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, "Mt32", [0, 0])), MatteRemoved);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, "Lr16", [0, 1])), OpaqueAlpha);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, "Lr32", [0, 1])), OpaqueAlpha);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), [0], Tag(Psd, Signature, Merged, [0, 0])), MatteRemoved);
        yield return static () => (Psd, Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, "ABCD", [1, 0x02, 0x03]), Tag(Psd, Signature, Merged, [0, 0])), MatteRemoved);
        yield return static () => (Psb, Join(LayerInfo(Psb, 0), GlobalMask(), Tag(Psb, "8B64", LayerTag, [0, 1])), OpaqueAlpha);
        yield return static () => (Psb, Join(LayerInfo(Psb, 0), GlobalMask(), Tag(Psb, Signature, "ABCD", [1, 0x02]), Tag(Psb, "8B64", Merged, [0, 0])), MatteRemoved);
    }

    /// <summary>Gets the invalid layout names.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidLayoutNames() => InvalidLayouts.Keys;

    /// <summary>Rejects an invalid header layout.</summary>
    /// <param name="name">The layout name.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidLayoutNames))]
    public async Task Decode_InvalidLayout_Throws(string name, CancellationToken token)
    {
        var input = PsdFixtureBytes.Make(InvalidLayouts[name], PsdCompression.Raw, new byte[ThreePlanes], token);
        await Assert.That(() => PsdImage.Decode(input, new byte[ImageSize.PixelBytes], token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a document whose header is damaged.</summary>
    /// <param name="mutation">The damage: 0 truncates, 1 corrupts the signature, 2 sets a reserved byte.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(0x02)]
    public async Task Decode_DamagedHeader_Throws(int mutation, CancellationToken token)
    {
        var input = PsdFixtureBytes.Make(new(Psd, 1, 1, 1, Byte, PsdColor.Gray), PsdCompression.Raw, [0], token);
        if (mutation == 1)
        {
            input[0] = 0;
        }
        else if (mutation == 0x02)
        {
            input[ReservedOffset] = 1;
        }

        var source = mutation == 0 ? input[..(HeaderLength - 1)] : input;
        await Assert.That(() => PsdImage.Decode(source, new byte[ImageSize.PixelBytes], token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an unknown document version.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_UnknownVersion_Throws(CancellationToken token)
    {
        var input = PsdFixtureBytes.Make(new(Psd, 1, 1, 1, Byte, PsdColor.Gray), PsdCompression.Raw, [0], token);
        input[VersionOffset + 1] = 0x03;
        await Assert.That(() => PsdImage.Decode(input, new byte[ImageSize.PixelBytes], token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects multichannel documents.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_Multichannel_Throws(CancellationToken token)
    {
        var input = PsdFixtureBytes.Make(new(Psd, 1, 1, 1, Byte, PsdColor.Multichannel), PsdCompression.Raw, [0], token);
        await Assert.That(() => PsdImage.Decode(input, new byte[ImageSize.PixelBytes], token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an indexed document with a short palette.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_ShortPalette_Throws(CancellationToken token)
    {
        var input = PsdFixtureBytes.Make(new(Psd, 1, 1, 1, Byte, PsdColor.Indexed), PsdCompression.Raw, [0], new(new byte[0x0A], default, default), token);
        await Assert.That(() => PsdImage.Decode(input, new byte[ImageSize.PixelBytes], token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid composite compression values.</summary>
    /// <param name="compression">The compression value.</param>
    /// <param name="depth">The sample depth.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(3, 1)]
    [Arguments(9, 8)]
    public async Task Decode_InvalidCompression_Throws(int compression, int depth, CancellationToken token)
    {
        var color = depth == 1 ? PsdColor.Bitmap : PsdColor.Gray;
        var input = PsdFixtureBytes.Make(new(Psd, 1, 1, 1, (ushort)depth, color), (PsdCompression)compression, [0], token);
        await Assert.That(() => PsdImage.Decode(input, new byte[ImageSize.PixelBytes], token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects documents that did not save a merged image, or that end before it.</summary>
    /// <param name="truncate">Whether to remove the composite instead of marking it absent.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_NoMergedImage_Throws(bool truncate, CancellationToken token)
    {
        var resources = truncate ? Array.Empty<byte>() : Resource(VersionResource, [0, 0, 0, 1, 0]);
        var input = PsdFixtureBytes.Make(new(Psd, 1, 1, 1, Byte, PsdColor.Gray), PsdCompression.Raw, [0], new(default, resources, default), token);
        var source = truncate ? input[..^(sizeof(ushort) + 1)] : input;
        await Assert.That(() => PsdImage.Decode(source, new byte[ImageSize.PixelBytes], token)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes a document whose version resource says a merged image exists.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_VersionResourceWithMergedImage_Decodes(CancellationToken token)
    {
        var resources = Resource(VersionResource, [0, 0, 0, 1, 1]);
        var output = Decode(new(Psd, 1, 1, 1, Byte, PsdColor.Gray), [0x40], new(default, resources, default), token);
        await Assert.That(output.AsSpan().SequenceEqual(GrayPixel)).IsTrue();
    }

    /// <summary>Treats the alpha plane as a saved selection when every channel has an identifier.</summary>
    /// <param name="identifiers">The resource bytes.</param>
    /// <param name="expected">The expected decoded pixel.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(ChannelResources))]
    public async Task Decode_AlphaIdentifiers_ChooseTheMeaningOfTheExtraPlane(byte[] identifiers, byte[] expected, CancellationToken token)
    {
        var resources = Resource(AlphaIdentifiers, identifiers);
        var output = Decode(new(Psd, 1, 1, FourPlanes, Byte, PsdColor.RedGreenBlue), MatteSample, new(default, resources, default), token);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Ignores a transparency index resource of the wrong size.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_MalformedTransparencyIndex_IsIgnored(CancellationToken token)
    {
        var palette = new byte[PsdPixels.PaletteLength];
        var resources = Resource(TransparencyIndex, [0, 0, 0]);
        var output = Decode(new(Psd, 1, 1, 1, Byte, PsdColor.Indexed), [0], new(palette, resources, default), token);
        await Assert.That(output[ImageSize.PixelBytes - 1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Reads the extra plane according to the layer and mask section.</summary>
    /// <param name="version">The document version.</param>
    /// <param name="layers">The layer and mask section body.</param>
    /// <param name="expected">The expected decoded pixel.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(LayerSections))]
    public async Task Decode_LayerSection_ChoosesTheMeaningOfTheExtraPlane(ushort version, byte[] layers, byte[] expected, CancellationToken token)
    {
        var output = Decode(new(version, 1, 1, FourPlanes, Byte, PsdColor.RedGreenBlue), MatteSample, new(default, default, layers), token);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects a layer tag with an unknown signature.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_BadLayerTagSignature_Throws(CancellationToken token)
    {
        var layers = Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, "XXXX", Merged, [0, 0]));
        var input = PsdFixtureBytes.Make(new(Psd, 1, 1, FourPlanes, Byte, PsdColor.RedGreenBlue), PsdCompression.Raw, MatteSample, new(default, default, layers), token);
        await Assert.That(() => PsdImage.Decode(input, new byte[ImageSize.PixelBytes], token)).Throws<InvalidDataException>();
    }

    /// <summary>Discards an ignored plane of a PackBits composite.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_PackBitsWithIgnoredPlane_DiscardsIt(CancellationToken token)
    {
        byte[] packed = [0, 2, 0, 2, 0, 2, 0, 2, 0, 0xFF, 0, 0x7F, 0, 0xBF, 0, 0x80];
        var output = Decode(new(Psd, 1, 1, FourPlanes, Byte, PsdColor.RedGreenBlue), packed, new(default, default, LayerInfo(Psd, 1)), token, PsdCompression.PackBits);
        await Assert.That(output.AsSpan().SequenceEqual(OpaqueAlpha)).IsTrue();
    }

    /// <summary>Rejects PackBits composites with trailing bytes or a short row.</summary>
    /// <param name="excess">Whether to add trailing data instead of shortening a row.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_DamagedPackBits_Throws(bool excess, CancellationToken token)
    {
        byte[] packed = excess ? [0, 0x02, 0, 0x40, 0x99] : [0, 1, 0x80];
        var input = PsdFixtureBytes.Make(new(Psd, 1, 1, 1, Byte, PsdColor.Gray), PsdCompression.PackBits, packed, token);
        await Assert.That(() => PsdImage.Decode(input, new byte[ImageSize.PixelBytes], token)).Throws<InvalidDataException>();
    }

    /// <summary>Skips prediction for an ignored plane of a predicted zlib composite.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_ZipPredictionWithIgnoredPlane_DiscardsIt(CancellationToken token)
    {
        var compressed = await PsdFixtureBytes.ZipAsync(MatteSample, token);
        var output = Decode(new(Psd, 1, 1, FourPlanes, Byte, PsdColor.RedGreenBlue), compressed, new(default, default, LayerInfo(Psd, 1)), token, PsdCompression.ZipPrediction);
        await Assert.That(output.AsSpan().SequenceEqual(OpaqueAlpha)).IsTrue();
    }

    /// <summary>Makes the palette entry transparent when the index resource has the right size.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_TransparencyIndexResource_MakesTheEntryTransparent(CancellationToken token)
    {
        var palette = new byte[PsdPixels.PaletteLength];
        var resources = Resource(TransparencyIndex, [0, 0]);
        var output = Decode(new(Psd, 1, 1, 1, Byte, PsdColor.Indexed), [0], new(palette, resources, default), token);
        await Assert.That(output[ImageSize.PixelBytes - 1]).IsEqualTo((byte)0);
    }

    /// <summary>Decodes the one-bit and floating-point layouts the header allows.</summary>
    /// <param name="depth">The sample depth.</param>
    /// <param name="channels">The number of channels.</param>
    /// <param name="sample">The raw plane bytes.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1, 1, "80")]
    [Arguments(1, 0x02, "8080")]
    [Arguments(0x10, 1, "8000")]
    [Arguments(0x10, 0x03, "800080008000")]
    [Arguments(0x20, 1, "3F000000")]
    [Arguments(0x20, 0x03, "3F0000003F0000003F000000")]
    public async Task Decode_AllowedDepthLayouts_Decode(int depth, int channels, string sample, CancellationToken token)
    {
        var multiple = channels == 1 ? PsdColor.Gray : PsdColor.RedGreenBlue;
        var output = Decode(new(Psd, 1, 1, (ushort)channels, (ushort)depth, depth == 1 ? PsdColor.Bitmap : multiple), Convert.FromHexString(sample), default, token);
        await Assert.That(output[ImageSize.PixelBytes - 1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Ignores a version resource that is too short to carry the merged-image flag.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_ShortVersionResource_IsIgnored(CancellationToken token)
    {
        var resources = Resource(VersionResource, [0, 0, 0, 1]);
        var output = Decode(new(Psd, 1, 1, 1, Byte, PsdColor.Gray), [0x40], new(default, resources, default), token);
        await Assert.That(output.AsSpan().SequenceEqual(GrayPixel)).IsTrue();
    }

    /// <summary>Ignores an alternate layer count tag that has no body.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_EmptyAlternateLayerCount_IsIgnored(CancellationToken token)
    {
        var layers = Join(LayerInfo(Psd, 0), GlobalMask(), Tag(Psd, Signature, "Lr16", []));
        var output = Decode(new(Psd, 1, 1, FourPlanes, Byte, PsdColor.RedGreenBlue), MatteSample, new(default, default, layers), token);
        await Assert.That(output.Length).IsEqualTo(ImageSize.PixelBytes);
    }

    /// <summary>Treats the extra plane of an indexed image as ignored.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_IndexedWithExtraPlane_IgnoresIt(CancellationToken token)
    {
        var palette = new byte[PsdPixels.PaletteLength];
        var output = Decode(new(Psd, 1, 1, 0x02, Byte, PsdColor.Indexed), [0, 0], new(palette, default, default), token);
        await Assert.That(output[ImageSize.PixelBytes - 1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Converts Lab at the lightness extremes and at both sample depths.</summary>
    /// <param name="lightness">The normalized lightness.</param>
    /// <param name="depth">The sample depth.</param>
    /// <param name="bright">Whether every channel should be near full scale.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0F, 8, false)]
    [Arguments(1F, 8, true)]
    [Arguments(0F, 0x10, false)]
    [Arguments(1F, 0x10, true)]
    public async Task WriteLab_Extremes_AreBlackAndWhite(float lightness, int depth, bool bright)
    {
        var neutral = PsdColorMath.LabNeutral(depth);
        var pixel = new byte[ImageSize.PixelBytes];
        PsdColorMath.WriteLab(lightness, neutral, neutral, depth, 1F, pixel);
        await Assert.That(pixel[ImageSize.PixelBytes - 1]).IsEqualTo(byte.MaxValue);
        await Assert.That(pixel[0] > 0xF0).IsEqualTo(bright);
        await Assert.That(pixel[0] < 0x10).IsEqualTo(!bright);
    }

    /// <summary>Builds a resource block.</summary>
    /// <param name="identifier">The resource identifier.</param>
    /// <param name="data">The resource data.</param>
    /// <returns>The block with an empty name and padding.</returns>
    private static byte[] Resource(ushort identifier, byte[] data)
    {
        List<byte> bytes = [.. "8BIM"u8, (byte)(identifier >> Byte), (byte)identifier, 0, 0];
        bytes.AddRange(Big(data.Length, sizeof(uint)));
        bytes.AddRange(data);
        if ((data.Length & 1) != 0)
        {
            bytes.Add(0);
        }

        return [.. bytes];
    }

    /// <summary>Writes a layer information section holding only a layer count.</summary>
    /// <param name="version">The document version.</param>
    /// <param name="count">The signed layer count.</param>
    /// <returns>The length-prefixed section.</returns>
    private static byte[] LayerInfo(ushort version, short count) => Prefixed(version, [(byte)(count >> Byte), (byte)count]);

    /// <summary>Writes a length prefix of the width used by the document version.</summary>
    /// <param name="version">The document version.</param>
    /// <param name="body">The section body.</param>
    /// <returns>The prefixed section.</returns>
    private static byte[] Prefixed(ushort version, byte[] body) => Join(Big(body.Length, version == Psd ? sizeof(uint) : sizeof(ulong)), body);

    /// <summary>Writes an empty global layer mask section.</summary>
    /// <returns>The four-byte length.</returns>
    private static byte[] GlobalMask() => new byte[sizeof(uint)];

    /// <summary>Writes a document-wide layer tag.</summary>
    /// <param name="version">The document version.</param>
    /// <param name="signature">The tag signature.</param>
    /// <param name="key">The tag key.</param>
    /// <param name="data">The tag data.</param>
    /// <returns>The tag, padded to an even length.</returns>
    private static byte[] Tag(ushort version, string signature, string key, byte[] data)
    {
        var wide = version == Psb && key is Merged or LayerTag;
        var padding = (data.Length & 1) == 0 ? [] : new byte[1];
        return Join(System.Text.Encoding.ASCII.GetBytes(signature), System.Text.Encoding.ASCII.GetBytes(key), Big(data.Length, wide ? sizeof(ulong) : sizeof(uint)), data, padding);
    }

    /// <summary>Writes a big-endian integer.</summary>
    /// <param name="value">The value.</param>
    /// <param name="width">The width in bytes.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Big(int value, int width)
    {
        var bytes = new byte[width];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(width - sizeof(uint)), (uint)value);
        return bytes;
    }

    /// <summary>Concatenates byte arrays.</summary>
    /// <param name="parts">The arrays.</param>
    /// <returns>The joined bytes.</returns>
    private static byte[] Join(params byte[][] parts)
    {
        List<byte> bytes = [];
        foreach (var part in parts)
        {
            bytes.AddRange(part);
        }

        return [.. bytes];
    }

    /// <summary>Decodes a one-pixel document.</summary>
    /// <param name="layout">The header layout.</param>
    /// <param name="pixels">The composite bytes.</param>
    /// <param name="sections">The optional sections.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <param name="compression">The composite compression.</param>
    /// <returns>The decoded pixel.</returns>
    private static byte[] Decode(PsdFixtureLayout layout, byte[] pixels, in PsdFixtureSections sections, CancellationToken token, PsdCompression compression = PsdCompression.Raw)
    {
        var input = PsdFixtureBytes.Make(layout, compression, pixels, sections, token);
        var output = new byte[ImageSize.PixelBytes];
        _ = PsdImage.Decode(input, output, token);
        return output;
    }
}
