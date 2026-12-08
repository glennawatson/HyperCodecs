// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds two-pixel uncompressed TIFF pages from a valid gray base, so that a test changes only the field it checks.</summary>
internal static class TiffTestPage
{
    /// <summary>The ImageWidth tag.</summary>
    internal const ushort ImageWidth = 256;

    /// <summary>The ImageLength tag.</summary>
    internal const ushort ImageLength = 257;

    /// <summary>The BitsPerSample tag.</summary>
    internal const ushort BitsPerSample = 258;

    /// <summary>The Compression tag.</summary>
    internal const ushort CompressionTag = 259;

    /// <summary>The PhotometricInterpretation tag.</summary>
    internal const ushort Photometric = 262;

    /// <summary>The FillOrder tag.</summary>
    internal const ushort FillOrderTag = 266;

    /// <summary>The StripOffsets tag.</summary>
    internal const ushort StripOffsets = 273;

    /// <summary>The SamplesPerPixel tag.</summary>
    internal const ushort SamplesPerPixel = 277;

    /// <summary>The RowsPerStrip tag.</summary>
    internal const ushort RowsPerStrip = 278;

    /// <summary>The StripByteCounts tag.</summary>
    internal const ushort StripByteCounts = 279;

    /// <summary>The PlanarConfiguration tag.</summary>
    internal const ushort PlanarConfiguration = 284;

    /// <summary>The Predictor tag.</summary>
    internal const ushort Predictor = 317;

    /// <summary>The InkSet tag.</summary>
    internal const ushort InkSet = 332;

    /// <summary>The ExtraSamples tag.</summary>
    internal const ushort ExtraSamples = 338;

    /// <summary>The SampleFormat tag.</summary>
    internal const ushort SampleFormat = 339;

    /// <summary>The PlanarConfiguration value of separate planes.</summary>
    internal const uint SeparatePlanes = 2;

    /// <summary>The bit depth of the base page.</summary>
    internal const uint EightBits = 8;

    /// <summary>The width of the pages in pixels.</summary>
    internal const int Width = 2;

    /// <summary>The number of bytes in the strip that the pages carry.</summary>
    internal const int StripLength = 32;

    /// <summary>The number of bytes of an RGBA image of one page.</summary>
    internal const int OutputBytes = Width * sizeof(uint);

    /// <summary>The PhotometricInterpretation value of a gray page where zero is black.</summary>
    internal const uint BlackIsZero = 1;

    /// <summary>The PhotometricInterpretation value of a red, green, blue page.</summary>
    internal const uint RedGreenBlue = 2;

    /// <summary>The PhotometricInterpretation value of a palette page.</summary>
    internal const uint Palette = 3;

    /// <summary>The PhotometricInterpretation value of a transparency mask.</summary>
    internal const uint Mask = 4;

    /// <summary>The PhotometricInterpretation value of a separated page.</summary>
    internal const uint Separated = 5;

    /// <summary>The PhotometricInterpretation value of a CIE L*a*b* page.</summary>
    internal const uint CieLab = 8;

    /// <summary>Builds a little-endian page.</summary>
    /// <param name="change">Changes the entries of the valid page, keyed by tag.</param>
    /// <returns>The file.</returns>
    internal static byte[] Make(Action<Dictionary<ushort, TiffTestEntry>> change) => Make(true, change);

    /// <summary>Builds a page.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="change">Changes the entries of the valid page, keyed by tag.</param>
    /// <returns>The file.</returns>
    internal static byte[] Make(bool littleEndian, Action<Dictionary<ushort, TiffTestEntry>> change) => Make(littleEndian, change, new byte[StripLength]);

    /// <summary>Builds a page that carries the given strip.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="change">Changes the entries of the valid page, keyed by tag.</param>
    /// <param name="strip">The bytes of the strip.</param>
    /// <returns>The file.</returns>
    internal static byte[] Make(bool littleEndian, Action<Dictionary<ushort, TiffTestEntry>> change, byte[] strip)
    {
        var entries = Valid();
        change(entries);
        return TiffTestFile.Build(littleEndian, strip, [[.. entries.Values]]);
    }

    /// <summary>Builds a little-endian BigTIFF page.</summary>
    /// <param name="change">Changes the entries of the valid page, keyed by tag.</param>
    /// <returns>The file.</returns>
    internal static byte[] MakeBig(Action<Dictionary<ushort, TiffTestEntry>> change)
    {
        var entries = Valid();
        entries[StripOffsets] = TiffTestEntry.Long(StripOffsets, TiffTestFile.BigDataOffset);
        change(entries);
        return TiffTestFile.BuildBig(true, new byte[StripLength], [[.. entries.Values]]);
    }

    /// <summary>Builds a little-endian page that carries the given strip.</summary>
    /// <param name="strip">The bytes of the strip.</param>
    /// <param name="changes">The entries to set.</param>
    /// <returns>The file.</returns>
    internal static byte[] WithStrip(byte[] strip, params TiffTestEntry[] changes) => Make(
        true,
        entries =>
        {
            foreach (var change in changes)
            {
                entries[change.Tag] = change;
            }
        },
        strip);

    /// <summary>Builds a little-endian page with the given entries replacing or adding to the valid ones.</summary>
    /// <param name="changes">The entries to set.</param>
    /// <returns>The file.</returns>
    internal static byte[] With(params TiffTestEntry[] changes) => Make(entries =>
    {
        foreach (var change in changes)
        {
            entries[change.Tag] = change;
        }
    });

    /// <summary>Makes the entries that give a three-plane page its three strips.</summary>
    /// <returns>The planar configuration, strip offsets and strip byte counts.</returns>
    internal static TiffTestEntry[] PlaneEntries() =>
    [
        TiffTestEntry.Short(PlanarConfiguration, SeparatePlanes),
        TiffTestEntry.Long(StripOffsets, TiffTestFile.DataOffset, TiffTestFile.DataOffset, TiffTestFile.DataOffset),
        TiffTestEntry.Long(StripByteCounts, StripLength, StripLength, StripLength),
    ];

    /// <summary>Makes the entries of a valid page.</summary>
    /// <returns>The entries, keyed by tag.</returns>
    internal static Dictionary<ushort, TiffTestEntry> Valid() => new()
    {
        [ImageWidth] = TiffTestEntry.Long(ImageWidth, Width),
        [ImageLength] = TiffTestEntry.Long(ImageLength, 1),
        [BitsPerSample] = TiffTestEntry.Short(BitsPerSample, EightBits),
        [CompressionTag] = TiffTestEntry.Short(CompressionTag, 1),
        [Photometric] = TiffTestEntry.Short(Photometric, BlackIsZero),
        [StripOffsets] = TiffTestEntry.Long(StripOffsets, TiffTestFile.DataOffset),
        [SamplesPerPixel] = TiffTestEntry.Short(SamplesPerPixel, 1),
        [RowsPerStrip] = TiffTestEntry.Long(RowsPerStrip, 1),
        [StripByteCounts] = TiffTestEntry.Long(StripByteCounts, StripLength),
    };
}
