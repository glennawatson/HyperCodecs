// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks the page-level fields of a TIFF: palettes, strip ranges, fax coding and tiles too large to decode.</summary>
public sealed class TiffPageFieldTests
{
    /// <summary>The ColorMap tag.</summary>
    private const ushort ColorMap = 320;

    /// <summary>The T4Options tag.</summary>
    private const ushort T4Options = 292;

    /// <summary>The TileWidth tag.</summary>
    private const ushort TileWidth = 322;

    /// <summary>The TileLength tag.</summary>
    private const ushort TileLength = 323;

    /// <summary>The TileOffsets tag.</summary>
    private const ushort TileOffsets = 324;

    /// <summary>The TileByteCounts tag.</summary>
    private const ushort TileByteCounts = 325;

    /// <summary>The LumaChromaCoefficients tag.</summary>
    private const ushort Coefficients = 529;

    /// <summary>The offset of the second pixel of a gray page with alpha.</summary>
    private const int LabSecondPixel = 2;

    /// <summary>The number of samples of a CIE L*a*b* page with alpha.</summary>
    private const int LabAlphaSamples = 4;

    /// <summary>The number of samples of a gray page with alpha.</summary>
    private const int TwoSamples = 2;

    /// <summary>The Compression value of JPEG.</summary>
    private const uint Jpeg = 7;

    /// <summary>The number of colours in an eight-bit palette, per channel.</summary>
    private const int PaletteColours = 256;

    /// <summary>The number of channels in a palette.</summary>
    private const int PaletteChannels = 3;

    /// <summary>A palette value that does not fit in 16 bits.</summary>
    private const ulong WidePaletteValue = 70_000;

    /// <summary>The Compression value of the modified Huffman fax coding.</summary>
    private const uint Huffman = 2;

    /// <summary>The Compression value of Group 3.</summary>
    private const uint Group3 = 3;

    /// <summary>The Compression value of Group 4.</summary>
    private const uint Group4 = 4;

    /// <summary>The Compression value of PackBits.</summary>
    private const uint PackBits = 32_773;

    /// <summary>The T4Options bit for two-dimensional coding.</summary>
    private const uint TwoDimensional = 1;

    /// <summary>A tile edge that makes a segment too large for one buffer.</summary>
    private const uint HugeTile = 1_073_741_824;

    /// <summary>A strip offset beyond the end of any test file.</summary>
    private const ulong FarOffset = 100_000;

    /// <summary>A strip length beyond the end of any test file.</summary>
    private const ulong FarLength = 100_000;

    /// <summary>The number of samples of a luma and chroma page.</summary>
    private const int ThreeSamples = 3;

    /// <summary>The PhotometricInterpretation value of luma and chroma.</summary>
    private const uint LumaChroma = 6;

    /// <summary>Checks that a palette page without a complete colour map, or with a value beyond 16 bits, is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BadPalette_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var wide = PalettePage(TiffTestEntry.Long(ColorMap, [.. Enumerable.Repeat(WidePaletteValue, PaletteColours * PaletteChannels)]));
        byte[][] files = [With(Short(Photometric, Palette)), PalettePage(Short(ColorMap, 0)), wide];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a palette page with a complete colour map decodes.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PalettePage_Decodes(CancellationToken cancellationToken)
    {
        var map = PalettePage(Short(ColorMap, [.. Enumerable.Repeat((ulong)ushort.MaxValue, PaletteColours * PaletteChannels)]));
        var output = new byte[OutputBytes];
        await Assert.That(TiffImages.Decode(map, 0, output, cancellationToken)).IsEqualTo(new(Width, 1));
        await Assert.That(output[0]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Checks that strips that are empty, outside the file or shorter than their rows are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BadStripRange_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(TiffTestEntry.Long(StripByteCounts, 0)),
            With(TiffTestEntry.Long(StripByteCounts, FarLength)),
            With(TiffTestEntry.Long(StripOffsets, FarOffset)),
            With(TiffTestEntry.Long(StripByteCounts, 1)),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that fax compression is refused for pages that are not one bit per pixel, and that every fax coding is selected.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FaxCompression_RequiresOneBitAndSelectsTheCoding(CancellationToken cancellationToken)
    {
        byte[][] notBilevel =
        [
            With(Short(CompressionTag, Group4)),
            With(Short(CompressionTag, Group4), Short(BitsPerSample, 1, 1), Short(SamplesPerPixel, TwoSamples)),
        ];
        foreach (var file in notBilevel)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }

        byte[][] bilevel =
        [
            With(Short(CompressionTag, Huffman), Short(BitsPerSample, 1)),
            With(Short(CompressionTag, Group3), Short(BitsPerSample, 1)),
            With(Short(CompressionTag, Group3), Short(BitsPerSample, 1), TiffTestEntry.Long(T4Options, TwoDimensional)),
            With(Short(CompressionTag, Group4), Short(BitsPerSample, 1)),
        ];
        foreach (var file in bilevel)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that tiles too large for one buffer are refused before any buffer is allocated.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HugeTiles_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = With(
            Short(CompressionTag, PackBits),
            TiffTestEntry.Long(TileOffsets, TiffTestFile.DataOffset),
            TiffTestEntry.Long(TileByteCounts, StripLength),
            TiffTestEntry.Long(TileWidth, HugeTile),
            TiffTestEntry.Long(TileLength, HugeTile));
        await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that colour models that need the colour decoder are refused by the native raster reader.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OpenRaster_ColourModelNeedingConversion_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var lab = With(Short(Photometric, CieLab));
        var jpeg = With(Short(CompressionTag, Jpeg));
        await Assert.That(() => TiffImages.OpenRaster(lab, 0, cancellationToken).Size).Throws<NotSupportedException>();
        await Assert.That(() => TiffImages.OpenRaster(jpeg, 0, cancellationToken).Size).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a luma and chroma field of the wrong type, or with no values, is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LumaChromaFieldOfTheWrongType_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            LumaChromaPage(Short(Coefficients, 1)),
            LumaChromaPage(new TiffTestEntry(Coefficients, TiffTestEntry.RationalType, [])),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that CIE L*a*b* pages with one or three colour samples and associated alpha are converted.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LabPages_AreConverted(CancellationToken cancellationToken)
    {
        var strip = new byte[StripLength];
        strip[0] = byte.MaxValue;
        strip[1] = byte.MaxValue;
        strip[LabSecondPixel] = byte.MaxValue;
        byte[][] files =
        [
            WithStrip(strip, Short(Photometric, CieLab)),
            WithStrip(strip, Short(Photometric, CieLab), Short(SamplesPerPixel, TwoSamples), Short(BitsPerSample, EightBits, EightBits), Short(ExtraSamples, 1)),
            WithStrip(strip, Short(Photometric, CieLab), Short(SamplesPerPixel, LabAlphaSamples), Short(BitsPerSample, EightBits, EightBits, EightBits, EightBits), Short(ExtraSamples, 1)),
        ];
        foreach (var file in files)
        {
            await Assert.That(TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).IsEqualTo(new(Width, 1));
        }
    }

    /// <summary>Makes a palette page of eight-bit indexes with the given extra entries.</summary>
    /// <param name="others">The entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] PalettePage(params TiffTestEntry[] others) => With([Short(Photometric, Palette), .. others]);

    /// <summary>Makes a luma and chroma page of uncompressed samples with the given extra entries.</summary>
    /// <param name="others">The entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] LumaChromaPage(params TiffTestEntry[] others) =>
        With([Short(Photometric, LumaChroma), Short(SamplesPerPixel, ThreeSamples), Short(BitsPerSample, EightBits, EightBits, EightBits), .. others]);

    /// <summary>Makes a directory entry holding shorts.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    private static TiffTestEntry Short(ushort tag, params ulong[] values) => TiffTestEntry.Short(tag, values);
}
