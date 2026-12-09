// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;
using static HyperCodecs.Tests.AvifComposer;

namespace HyperCodecs.Tests;

/// <summary>Decodes recomposed AVIF containers with unusual or damaged boxes.</summary>
public sealed class AvifContainerTests
{
    /// <summary>The width and height of the coded image.</summary>
    private const int Side = 16;

    /// <summary>The width of a 32-bit item location field.</summary>
    private const int Word = 4;

    /// <summary>The AV1 item type.</summary>
    private const string Av01 = "av01";

    /// <summary>The number of brands that need more than one search batch.</summary>
    private const int ManyBrands = 5000;

    /// <summary>The widths of 32-bit offsets and lengths without a base offset or index.</summary>
    private static readonly (int Offset, int Length, int Base, int Index) Plain = (Word, Word, 0, 0);

    /// <summary>The metadata edits that must be rejected as invalid data.</summary>
    private static readonly Dictionary<string, Action<AvifComposer>> InvalidEdits = new(StringComparer.Ordinal)
    {
        ["not-avif"] = static composer => composer.Set(Part.FileType, Ftyp("heic", "mif1")),
        ["pitm-version"] = static composer => composer.Set(Part.PrimaryItem, FullBox("pitm", 0x02, 0, Number(0x02, 1))),
        ["pitm-zero"] = static composer => composer.Set(Part.PrimaryItem, Pitm(0, 0)),
        ["pitm-trailing"] = static composer => composer.Set(Part.PrimaryItem, FullBox("pitm", 0, 0, Number(0x02, 1), [0])),
        ["pitm-missing"] = static composer => composer.Set(Part.PrimaryItem, null),
        ["iinf-version"] = static composer => composer.Set(Part.ItemInformation, FullBox("iinf", 0x02, 0, Number(Word, 0))),
        ["iinf-missing"] = static composer => composer.Set(Part.ItemInformation, null),
        ["iinf-no-entry"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 0x05, 0, Av01))),
        ["iinf-old-entry"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x01, 1, 0, Av01))),
        ["iinf-other-box"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Box("free", Number(Word, 0)))),
        ["iloc-version"] = static composer => composer.SetLocation(Iloc(0x03, Plain, Whole())),
        ["iloc-width"] = static composer => composer.SetLocation(Iloc(0, (0x03, Word, 0, 0), Whole())),
        ["iloc-index-width"] = static composer => composer.SetLocation(Iloc(0, (Word, Word, 0, Word), Whole())),
        ["iloc-missing"] = static composer => composer.SetLocation(null),
        ["iloc-no-entry"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(0x07, 0, 0, 0, [(0, 1)]))),
        ["iloc-no-extents"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, []))),
        ["extent-offset"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0xFFFFFF, 1)]))),
        ["extent-length"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0, 0xFFFFFF)]))),
        ["extent-implicit"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0, 0), (0, 0)]))),
        ["property-missing"] = static composer => composer.Set(Part.PropertyAssociation, null),
        ["property-container-missing"] = static composer => composer.Set(Part.PropertyContainer, null),
        ["ipma-version"] = static composer => composer.Set(Part.PropertyAssociation, FullBox("ipma", 0x02, 0, Number(Word, 0))),
        ["ipma-flags"] = static composer => composer.Set(Part.PropertyAssociation, FullBox("ipma", 0, 0x02, Number(Word, 0))),
        ["ipma-trailing"] = static composer => composer.Set(Part.PropertyAssociation, FullBox("ipma", 0, 0, Number(Word, 0), [0])),
        ["ispe-version"] = static composer => composer.Set(Part.PropertyContainer, Ipco(FullBox("ispe", 1, 0, Number(Word, Side, Side)))),
        ["ispe-zero"] = static composer => composer.Set(Part.PropertyContainer, Ipco(Ispe(0, Side))),
        ["ispe-zero-height"] = static composer => composer.Set(Part.PropertyContainer, Ipco(Ispe(Side, 0))),
        ["ispe-huge-width"] = static composer => composer.Set(Part.PropertyContainer, Ipco(Ispe(0x8000_0000, Side))),
        ["ispe-huge-height"] = static composer => composer.Set(Part.PropertyContainer, Ipco(Ispe(Side, 0x8000_0000))),
        ["ispe-trailing"] = static composer => composer.Set(Part.PropertyContainer, Ipco(FullBox("ispe", 0, 0, Number(Word, Side, Side), [0]))),
        ["ispe-twice"] = static composer => composer.Set(Part.PropertyAssociation, Ipma(0, false, (1, [1, 1]))),
        ["clap-after-irot"] = static composer => Associate(composer, [Ispe(Side, Side), Box("irot", [0]), Clap(Side, Side, 0, 0)], 1, 0x02, 0x03),
        ["clap-twice"] = static composer => Associate(composer, [Ispe(Side, Side), Clap(Side, Side, 0, 0)], 1, 0x02, 0x02),
        ["irot-twice"] = static composer => Associate(composer, [Ispe(Side, Side), Box("irot", [0])], 1, 0x02, 0x02),
        ["iprp-index"] = static composer => composer.Set(Part.PropertyAssociation, Ipma(0, false, (1, [1, 0x09]))),
    };

    /// <summary>The metadata edits that must be rejected as unsupported.</summary>
    private static readonly Dictionary<string, Action<AvifComposer>> UnsupportedEdits = new(StringComparer.Ordinal)
    {
        ["no-meta"] = static composer => composer.OmitMetadata = true,
        ["protected"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 1, 1, Av01))),
        ["item-type"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 1, 0, "hvc1"))),
        ["iloc-method"] = static composer => composer.SetLocation(Iloc(0x01, Plain, Item(1, 0x02, 0, 0, [(0, 1)]))),
        ["iloc-reference"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 1, 0, [(0, 1)]))),
        ["references"] = static composer => composer.Set(Part.ItemReference, Iref(0, Reference("cdsc", 0, 1, 0x02))),
        ["clap"] = static composer => Associate(composer, [Ispe(Side, Side), Clap(Side, Side, 0, 0)], 1, 0x02),
        ["irot"] = static composer => Associate(composer, [Ispe(Side, Side), Box("irot", [0])], 1, 0x02),
        ["imir"] = static composer => Associate(composer, [Ispe(Side, Side), Box("imir", [0])], 1, 0x02),
        ["operating-point"] = static composer => Associate(composer, [Ispe(Side, Side), Box("a1op", [0])], 1, 0x02),
        ["layer-select"] = static composer => Associate(composer, [Ispe(Side, Side), Box("lsel", [0, 0])], 1, 0x02),
        ["layer-index"] = static composer => Associate(composer, [Ispe(Side, Side), Box("a1lx", [0])], 1, 0x02),
        ["essential-unknown"] = static composer => Associate(composer, [Ispe(Side, Side), Box("zzzz", [0])], 1, 0x82),
    };

    /// <summary>The metadata edits that must still decode.</summary>
    private static readonly Dictionary<string, Action<AvifComposer>> AcceptedEdits = new(StringComparer.Ordinal)
    {
        ["compatible-brand"] = static composer => composer.Set(Part.FileType, Ftyp("mif1", "mif1", "avif")),
        ["sequence-brand"] = static composer => composer.Set(Part.FileType, Ftyp("avis", "mif1")),
        ["pitm-wide"] = static composer => composer.Set(Part.PrimaryItem, Pitm(1, 1)),
        ["iinf-wide"] = static composer => composer.Set(Part.ItemInformation, Iinf(1, Infe(0x03, 1, 0, Av01))),
        ["iinf-other-first"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 0x09, 0, "Exif"), Infe(0x02, 1, 0, Av01))),
        ["iinf-unknown-entry"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x04, 1, 0, Av01), Infe(0x02, 1, 0, Av01))),
        ["iloc-wide"] = static composer => composer.SetLocation(Iloc(0x02, (Word, Word, 0, Word), Whole())),
        ["iloc-big-offsets"] = static composer => composer.SetLocation(Iloc(0x01, (0x08, 0x08, 0, 0), Whole())),
        ["iloc-implicit-length"] = static composer =>
        {
            composer.SetLocation(Iloc(0x01, Plain, Item(1, 0x01, 0, 0, [(0, 0)])));
            composer.Set(Part.ItemData, Box("idat", Av1()));
            composer.Set(Part.MediaData, []);
        },
        ["iloc-split-extents"] = static composer =>
        {
            var half = (ulong)Av1().Length / 0x02;
            composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0, half), (half, (ulong)Av1().Length - half)])));
        },
        ["iloc-item-data"] = static composer =>
        {
            composer.SetLocation(Iloc(0x01, Plain, Item(1, 0x01, 0, 0, [(0, (ulong)Av1().Length)])));
            composer.Set(Part.ItemData, Box("idat", Av1()));
            composer.Set(Part.MediaData, []);
        },
        ["iloc-base-offset"] = static composer =>
        {
            composer.SetLocation(Iloc(0x01, (Word, Word, Word, 0), Item(1, 0x01, 0, 0x02, [(0, (ulong)Av1().Length)])));
            composer.Set(Part.ItemData, Box("idat", [0, 0, .. Av1()]));
            composer.Set(Part.MediaData, []);
        },
        ["ipma-wide"] = static composer => composer.Set(Part.PropertyAssociation, Ipma(0, true, (1, [1]))),
        ["ipma-version-one"] = static composer => composer.Set(Part.PropertyAssociation, Ipma(1, false, (1, [1]))),
        ["ipma-other-item"] = static composer => composer.Set(Part.PropertyAssociation, Ipma(0, false, (0x05, [1]), (1, [1]))),
        ["ipma-zero-index"] = static composer => composer.Set(Part.PropertyAssociation, Ipma(0, false, (1, [0, 1]))),
        ["unknown-property"] = static composer => Associate(composer, [Ispe(Side, Side), Box("zzzz", [0])], 1, 0x02),
        ["essential-known"] = static composer => Associate(composer, [Ispe(Side, Side), Box("av1C", [0]), Box("pixi", [0]), Box("colr", [0]), Box("pasp", [0])], 1, 0x82, 0x83, 0x84, 0x85),
    };

    /// <summary>Gets the names of the invalid cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidNames() => InvalidEdits.Keys;

    /// <summary>Gets the names of the unsupported cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> UnsupportedNames() => UnsupportedEdits.Keys;

    /// <summary>Gets the names of the accepted cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> AcceptedNames() => AcceptedEdits.Keys;

    /// <summary>Decodes the unedited container.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ComposedContainer_MatchesTheSource(CancellationToken cancellationToken)
    {
        var decoded = new byte[Side * Side * ImageSize.PixelBytes];
        var size = AvifImages.Decode(Valid().Build(), decoded, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Side, Side));
        await Assert.That(decoded.AsSpan().SequenceEqual(Pixels())).IsTrue();
    }

    /// <summary>Rejects containers with damaged boxes.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidNames))]
    public async Task Decode_DamagedContainer_Throws(string name, CancellationToken cancellationToken)
    {
        var composer = Valid();
        InvalidEdits[name](composer);
        var file = composer.Build();
        var decoded = new byte[Side * Side * ImageSize.PixelBytes];
        await Assert.That(() => AvifImages.Decode(file, decoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects containers that use unsupported features.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedNames))]
    public async Task Decode_UnsupportedContainer_Throws(string name, CancellationToken cancellationToken)
    {
        var composer = Valid();
        UnsupportedEdits[name](composer);
        var file = composer.Build();
        var decoded = new byte[Side * Side * ImageSize.PixelBytes];
        await Assert.That(() => AvifImages.Decode(file, decoded, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes containers that use optional layouts.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(AcceptedNames))]
    public async Task Decode_OptionalLayout_MatchesTheSource(string name, CancellationToken cancellationToken)
    {
        var composer = Valid();
        AcceptedEdits[name](composer);
        var decoded = new byte[Side * Side * ImageSize.PixelBytes];
        _ = AvifImages.Decode(composer.Build(), decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(Pixels())).IsTrue();
    }

    /// <summary>Rejects repeated extents that would expand beyond the file.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RepeatedExtents_ThrowsWhenLargerThanTheFile(CancellationToken cancellationToken)
    {
        var composer = Valid();
        var extents = Enumerable.Repeat((0UL, (ulong)Av1().Length), 0x10).ToArray();
        composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, extents)));
        var file = composer.Build();
        var decoded = new byte[Side * Side * ImageSize.PixelBytes];
        await Assert.That(() => AvifImages.Decode(file, decoded, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects extents whose total length does not fit an array.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPrimaryAv1ByteCount_ExtentsOverflow_Throws(CancellationToken cancellationToken)
    {
        const int Megabyte = 1 << 20;
        const int Repeats = 0x8C0;
        var composer = Valid();
        composer.Set(Part.MediaData, new byte[Megabyte]);
        var extents = Enumerable.Repeat((0UL, (ulong)Megabyte), Repeats).ToArray();
        composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, extents)));
        var file = composer.Build();
        await Assert.That(() => AvifImages.GetPrimaryAv1ByteCount(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an item whose data source is empty.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPrimaryAv1ByteCount_EmptyItemData_Throws(CancellationToken cancellationToken)
    {
        var composer = Valid();
        composer.SetLocation(Iloc(0x01, Plain, Item(1, 0x01, 0, 0, [(0, 0)])));
        composer.Set(Part.ItemData, Box("idat"));
        var file = composer.Build();
        await Assert.That(() => AvifImages.GetPrimaryAv1ByteCount(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reports the transformed dimensions for crop and rotation properties.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("crop", 0x08, 0x08)]
    [Arguments("rotate-quarter", Side, Side)]
    [Arguments("rotate-half", Side, Side)]
    [Arguments("crop-rotate", 0x08, 0x0C)]
    public async Task GetSize_CropAndRotate_ReturnsDisplayDimensions(string name, int width, int height, CancellationToken cancellationToken)
    {
        var composer = Valid();
        var properties = name switch
        {
            "crop" => new[] { Ispe(Side, Side), Clap(0x08, 0x08, 0, 0) },
            "rotate-quarter" => [Ispe(Side, Side), Box("irot", [1])],
            "rotate-half" => [Ispe(Side, Side), Box("irot", [0x02])],
            _ => [Ispe(Side, Side), Clap(0x0C, 0x08, 0, 0), Box("irot", [1])],
        };
        Associate(composer, properties, 1, [.. Enumerable.Range(0x02, properties.Length - 1).Select(static index => (ushort)index)]);
        var size = AvifImages.GetSize(composer.Build(), cancellationToken);
        await Assert.That(size).IsEqualTo(new(width, height));
    }

    /// <summary>Rejects damaged crop and rotation properties.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("numerator-zero")]
    [Arguments("denominator-zero")]
    [Arguments("fractional")]
    [Arguments("offset-denominator")]
    [Arguments("negative-origin")]
    [Arguments("fractional-origin")]
    [Arguments("origin-outside")]
    [Arguments("trailing")]
    [Arguments("rotation-length")]
    [Arguments("rotation-value")]
    public async Task GetSize_DamagedCropOrRotation_Throws(string name, CancellationToken cancellationToken)
    {
        var composer = Valid();
        var property = name switch
        {
            "numerator-zero" => Box("clap", Number(Word, 0, 1, 0x08, 1, 0, 1, 0, 1)),
            "denominator-zero" => Box("clap", Number(Word, 0x08, 0, 0x08, 1, 0, 1, 0, 1)),
            "fractional" => Box("clap", Number(Word, 0x09, 0x02, 0x08, 1, 0, 1, 0, 1)),
            "offset-denominator" => Box("clap", Number(Word, 0x08, 1, 0x08, 1, 0, 0, 0, 1)),
            "negative-origin" => Box("clap", Number(Word, 0x08, 1, 0x08, 1, 0xFFFFFFF0, 1, 0, 1)),
            "fractional-origin" => Box("clap", Number(Word, 0x08, 1, 0x08, 1, 1, 0x02, 0, 1)),
            "origin-outside" => Box("clap", Number(Word, 0x08, 1, 0x08, 1, 0x20, 1, 0, 1)),
            "trailing" => Box("clap", Number(Word, 0x08, 1, 0x08, 1, 0, 1, 0, 1), [0]),
            "rotation-length" => Box("irot", [0, 0]),
            _ => Box("irot", [0x04]),
        };
        Associate(composer, [Ispe(Side, Side), property], 1, 0x02);
        var file = composer.Build();
        await Assert.That(() => AvifImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Detects AVIF brands among unrelated ones, including past a search batch.</summary>
    /// <param name="cancellationToken">Cancels detection.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_BrandLists_AreScanned(CancellationToken cancellationToken)
    {
        var many = Enumerable.Repeat("mif1", ManyBrands).ToArray();
        await Assert.That(AvifBoxes.Matches(Box("ftyp", "avif"u8.ToArray()), cancellationToken)).IsFalse();
        await Assert.That(AvifBoxes.Matches(Box("ftyp", "avifx"u8.ToArray()), cancellationToken)).IsFalse();
        await Assert.That(AvifBoxes.Matches(Ftyp("mif1", "mif1", "heic"), cancellationToken)).IsFalse();
        await Assert.That(AvifBoxes.Matches(Ftyp("mif1", [.. many, "avif"]), cancellationToken)).IsTrue();
        await Assert.That(AvifBoxes.Matches(Ftyp("mif1", [.. many, "mif1"]), cancellationToken)).IsFalse();
        await Assert.That(AvifBoxes.Matches(Box("free"), cancellationToken)).IsFalse();
    }

    /// <summary>Builds a valid single-image container.</summary>
    /// <returns>The composer.</returns>
    private static AvifComposer Valid()
    {
        var composer = new AvifComposer();
        composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 1, 0, Av01)));
        composer.SetLocation(Iloc(0, Plain, Whole()));
        composer.Set(Part.PropertyContainer, Ipco(Ispe(Side, Side)));
        composer.Set(Part.PropertyAssociation, Ipma(0, false, (1, [1])));
        composer.Set(Part.MediaData, Av1());
        return composer;
    }

    /// <summary>Describes the item as one extent covering the media data.</summary>
    /// <returns>The location entry.</returns>
    private static IlocItem Whole() => Item(1, 0, 0, 0, [(0, (ulong)Av1().Length)]);

    /// <summary>Gets the coded image bytes.</summary>
    /// <returns>The AV1 item payload.</returns>
    private static byte[] Av1()
    {
        var writer = new ArrayBufferWriter<byte>();
        AvifEncoder.Encode(Pixels(), new(Side, Side), writer, CancellationToken.None);
        var encoded = writer.WrittenSpan;
        var payload = new byte[AvifImages.GetPrimaryAv1ByteCount(encoded, CancellationToken.None)];
        _ = AvifImages.CopyPrimaryAv1(encoded, payload, CancellationToken.None);
        return payload;
    }

    /// <summary>Gets the source pixels.</summary>
    /// <returns>Opaque pixels using two grays.</returns>
    private static byte[] Pixels()
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        var pixels = new byte[Side * Side * ImageSize.PixelBytes];
        for (var index = 0; index < Side * Side; index++)
        {
            var luma = (byte)((index & 1) == 0 ? 0x20 : 0xE0);
            pixels.AsSpan(index * ImageSize.PixelBytes, Alpha).Fill(luma);
            pixels[(index * ImageSize.PixelBytes) + Alpha] = byte.MaxValue;
        }

        return pixels;
    }

    /// <summary>Writes a clean aperture property with whole-pixel dimensions and a given offset.</summary>
    /// <param name="width">The crop width.</param>
    /// <param name="height">The crop height.</param>
    /// <param name="horizontalOffset">The horizontal offset numerator.</param>
    /// <param name="verticalOffset">The vertical offset numerator.</param>
    /// <returns>The property box.</returns>
    private static byte[] Clap(uint width, uint height, uint horizontalOffset, uint verticalOffset) =>
        Box("clap", Number(Word, width, 1, height, 1, horizontalOffset, 1, verticalOffset, 1));

    /// <summary>Replaces the properties and associates some of them with the primary item.</summary>
    /// <param name="composer">The composer.</param>
    /// <param name="properties">The property boxes.</param>
    /// <param name="item">The item identifier.</param>
    /// <param name="indices">The association bytes that follow the spatial extents.</param>
    private static void Associate(AvifComposer composer, byte[][] properties, uint item, params ushort[] indices)
    {
        composer.Set(Part.PropertyContainer, Ipco(properties));
        composer.Set(Part.PropertyAssociation, Ipma(0, false, (item, [1, .. indices])));
    }
}
