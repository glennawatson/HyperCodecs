// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds one-row TIFF-FX pages from a valid Group 4 base, so that a test changes only the field it checks.</summary>
internal static class TiffFaxTestPage
{
    /// <summary>The NewSubfileType tag.</summary>
    internal const ushort NewSubfileType = 254;

    /// <summary>The ImageWidth tag.</summary>
    internal const ushort ImageWidth = 256;

    /// <summary>The ImageLength tag.</summary>
    internal const ushort ImageLength = 257;

    /// <summary>The BitsPerSample tag.</summary>
    internal const ushort BitsPerSample = 258;

    /// <summary>The Compression tag.</summary>
    internal const ushort Compression = 259;

    /// <summary>The PhotometricInterpretation tag.</summary>
    internal const ushort Photometric = 262;

    /// <summary>The FillOrder tag.</summary>
    internal const ushort FillOrder = 266;

    /// <summary>The StripOffsets tag.</summary>
    internal const ushort StripOffsets = 273;

    /// <summary>The SamplesPerPixel tag.</summary>
    internal const ushort SamplesPerPixel = 277;

    /// <summary>The RowsPerStrip tag.</summary>
    internal const ushort RowsPerStrip = 278;

    /// <summary>The StripByteCounts tag.</summary>
    internal const ushort StripByteCounts = 279;

    /// <summary>The XResolution tag.</summary>
    internal const ushort XResolution = 282;

    /// <summary>The YResolution tag.</summary>
    internal const ushort YResolution = 283;

    /// <summary>The T4Options tag.</summary>
    internal const ushort T4Options = 292;

    /// <summary>The T6Options tag.</summary>
    internal const ushort T6Options = 293;

    /// <summary>The ResolutionUnit tag.</summary>
    internal const ushort ResolutionUnit = 296;

    /// <summary>The PageNumber tag.</summary>
    internal const ushort PageNumber = 297;

    /// <summary>The Predictor tag.</summary>
    internal const ushort Predictor = 317;

    /// <summary>The TileOffsets tag.</summary>
    internal const ushort TileOffsets = 324;

    /// <summary>The ExtraSamples tag.</summary>
    internal const ushort ExtraSamples = 338;

    /// <summary>The SampleFormat tag.</summary>
    internal const ushort SampleFormat = 339;

    /// <summary>The ProfileType tag.</summary>
    internal const ushort ProfileType = 401;

    /// <summary>The FaxProfile tag.</summary>
    internal const ushort FaxProfile = 402;

    /// <summary>The CodingMethods tag.</summary>
    internal const ushort CodingMethods = 403;

    /// <summary>The width, in pixels, of a standard page.</summary>
    internal const int StandardWidth = 1728;

    /// <summary>The resolution unit for inches.</summary>
    internal const uint Inch = 2;

    /// <summary>The NewSubfileType value of a document page.</summary>
    private const uint DocumentPage = 2;

    /// <summary>The compression value for Group 4.</summary>
    private const uint Group4 = 4;

    /// <summary>The standard horizontal resolution in the metric profile.</summary>
    private const uint HorizontalDotsPerInch = 204;

    /// <summary>The fine vertical resolution in the metric profile.</summary>
    private const uint VerticalDotsPerInch = 196;

    /// <summary>Gets the coded bytes of one white row in Group 4.</summary>
    private static ReadOnlySpan<byte> Strip => [0x80, 0x08, 0x00, 0x80];

    /// <summary>Builds a little-endian page.</summary>
    /// <param name="change">Changes the entries of the valid page, keyed by tag.</param>
    /// <returns>The file.</returns>
    internal static byte[] Make(Action<Dictionary<ushort, TiffTestEntry>> change) => Make(true, change);

    /// <summary>Builds a page.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="change">Changes the entries of the valid page, keyed by tag.</param>
    /// <returns>The file.</returns>
    internal static byte[] Make(bool littleEndian, Action<Dictionary<ushort, TiffTestEntry>> change)
    {
        var entries = Valid();
        change(entries);
        return TiffTestFile.Build(littleEndian, Strip, [[.. entries.Values]]);
    }

    /// <summary>Makes the entries of a valid page.</summary>
    /// <returns>The entries, keyed by tag.</returns>
    private static Dictionary<ushort, TiffTestEntry> Valid()
    {
        TiffTestEntry[] entries =
        [
            TiffTestEntry.Long(NewSubfileType, DocumentPage),
            TiffTestEntry.Long(ImageWidth, (uint)StandardWidth),
            TiffTestEntry.Long(ImageLength, 1),
            TiffTestEntry.Short(BitsPerSample, 1),
            TiffTestEntry.Short(Compression, Group4),
            TiffTestEntry.Short(Photometric, 0),
            TiffTestEntry.Short(FillOrder, 1),
            TiffTestEntry.Long(StripOffsets, TiffTestFile.DataOffset),
            TiffTestEntry.Short(SamplesPerPixel, 1),
            TiffTestEntry.Long(RowsPerStrip, 1),
            TiffTestEntry.Long(StripByteCounts, (uint)Strip.Length),
            TiffTestEntry.Rational(XResolution, HorizontalDotsPerInch, 1),
            TiffTestEntry.Rational(YResolution, VerticalDotsPerInch, 1),
            TiffTestEntry.Long(T6Options, 0),
            TiffTestEntry.Short(ResolutionUnit, Inch),
            TiffTestEntry.Short(PageNumber, 0, 1),
        ];
        return entries.ToDictionary(static entry => entry.Tag);
    }
}
