// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.TiffFax;

/// <summary>Validates the fields that determine how a TIFF-FX bilevel page is interpreted.</summary>
internal static class TiffFaxPage
{
    /// <summary>The NewSubfileType value identifying a document page.</summary>
    internal const uint DocumentPage = 2;

    /// <summary>The stored order that puts the first encoded bit in the least significant position.</summary>
    internal const uint LeastSignificantFirst = 2;

    /// <summary>The TIFF compression value for Group 3.</summary>
    internal const uint Group3Compression = 3;

    /// <summary>The TIFF compression value for Group 4.</summary>
    internal const uint Group4Compression = 4;

    /// <summary>The T4Options flag for two-dimensional coding.</summary>
    private const uint TwoDimensional = 1;

    /// <summary>The T4Options flag for uncompressed mode, which fax disallows.</summary>
    private const uint T4Uncompressed = 1 << 1;

    /// <summary>The CodingMethods bit for Modified Huffman.</summary>
    private const uint ModifiedHuffman = 1 << 1;

    /// <summary>The CodingMethods bit for Modified READ.</summary>
    private const uint ModifiedRead = 1 << 2;

    /// <summary>The CodingMethods bit for T.6 compression.</summary>
    private const uint ModifiedModifiedRead = 1 << 3;

    /// <summary>The CodingMethods bit for unspecified compression.</summary>
    private const uint UnspecifiedCoding = 1;

    /// <summary>The FaxProfile value that declares baseline monochrome fax.</summary>
    private const uint ProfileS = (uint)TiffFaxProfile.Minimal;

    /// <summary>The FaxProfile value that declares extended monochrome fax.</summary>
    private const uint ProfileF = (uint)TiffFaxProfile.Extended;

    /// <summary>Validates a page's profile, geometry and compressed strip locations.</summary>
    /// <param name="page">The page directory.</param>
    /// <param name="global">The optional global fax parameters.</param>
    /// <param name="cancellationToken">Cancels strip validation.</param>
    /// <returns>The stored pixel dimensions.</returns>
    /// <exception cref="InvalidDataException">The fax page is structurally invalid.</exception>
    /// <exception cref="NotSupportedException">The fax page declares an unsupported profile.</exception>
    internal static ImageSize Validate(TiffFaxDirectory page, TiffFaxDirectory global, CancellationToken cancellationToken)
    {
        var profile = ReadProfile(page, global);
        ValidateSamples(page);
        var width = page.ReadNumbers(TiffFaxTag.ImageWidth, 1).At(0);
        var height = page.ReadNumbers(TiffFaxTag.ImageLength, 1).At(0);
        TiffFaxResolution.Validate(page, width, profile == ProfileS);
        if (height == 0 || height > int.MaxValue / width / ImageSize.PixelBytes)
        {
            throw new InvalidDataException("Invalid TIFF-FX page height.");
        }

        var coding = ReadCoding(page);
        ValidateCodingSummary(page, global, coding);
        var strips = ValidateStrips(page, height, cancellationToken);
        if (profile == ProfileS)
        {
            ValidateMinimalProfile(page, coding, strips);
        }

        return new((int)width, (int)height);
    }

    /// <summary>Reads the image's profile declaration before its global fallback.</summary>
    /// <param name="page">The page directory.</param>
    /// <param name="global">The optional global fax parameters.</param>
    /// <returns>The declared supported profile, or null if unspecified.</returns>
    /// <exception cref="InvalidDataException">The declared profile type is invalid.</exception>
    /// <exception cref="NotSupportedException">The declared fax profile is unsupported.</exception>
    private static uint? ReadProfile(TiffFaxDirectory page, TiffFaxDirectory global)
    {
        var profileType = page.ReadScalar(TiffFaxTag.ProfileType, TiffFaxField.Long)
            ?? global.ReadScalar(TiffFaxTag.ProfileType, TiffFaxField.Long);
        if (profileType > 1)
        {
            throw new InvalidDataException("Invalid TIFF-FX ProfileType field.");
        }

        var profile = page.ReadScalar(TiffFaxTag.FaxProfile, TiffFaxField.Byte)
            ?? global.ReadScalar(TiffFaxTag.FaxProfile, TiffFaxField.Byte);
        if (profile is not (null or ProfileS or ProfileF))
        {
            throw new NotSupportedException($"TIFF-FX fax profile {profile} is not supported.");
        }

        return profile;
    }

    /// <summary>Requires the sample representation and bit order of a bilevel page.</summary>
    /// <param name="page">The page directory.</param>
    /// <exception cref="InvalidDataException">Sample fields are invalid or incompatible.</exception>
    private static void ValidateSamples(TiffFaxDirectory page)
    {
        var bits = page.ReadScalar(TiffFaxTag.BitsPerSample, TiffFaxField.Short) ?? 1;
        var samples = page.ReadScalar(TiffFaxTag.SamplesPerPixel, TiffFaxField.Short) ?? 1;
        var photometric = page.ReadScalar(TiffFaxTag.PhotometricInterpretation, TiffFaxField.Short);
        if (bits != 1 || samples != 1 || photometric is not (0 or 1))
        {
            throw new InvalidDataException("A black-and-white TIFF-FX page requires one bilevel sample per pixel.");
        }

        var fill = page.ReadScalar(TiffFaxTag.FillOrder, TiffFaxField.Short) ?? 1;
        if (fill is not (1 or LeastSignificantFirst))
        {
            throw new InvalidDataException("Invalid TIFF-FX FillOrder field.");
        }

        ValidatePageLayout(page);
    }

    /// <summary>Rejects layouts that would change interpretation of the compressed fax strips.</summary>
    /// <param name="page">The page directory.</param>
    /// <exception cref="InvalidDataException">The directory does not describe a fax page.</exception>
    private static void ValidatePageLayout(TiffFaxDirectory page)
    {
        if (page.ReadScalar(TiffFaxTag.NewSubfileType, TiffFaxField.Long) != DocumentPage)
        {
            throw new InvalidDataException("A TIFF-FX image directory must identify a document page.");
        }

        var predictor = page.ReadScalar(TiffFaxTag.Predictor, TiffFaxField.Short) ?? 1;
        var sampleFormat = page.ReadScalar(TiffFaxTag.SampleFormat, TiffFaxField.Short) ?? 1;
        if (predictor != 1 || sampleFormat != 1 || page.HasTag(TiffFaxTag.TileOffsets) || page.HasTag(TiffFaxTag.ExtraSamples))
        {
            throw new InvalidDataException("A TIFF-FX bilevel page requires unsigned samples in strips without a predictor.");
        }

        page.ValidatePageNumber();
    }

    /// <summary>Determines which CCITT method the page uses.</summary>
    /// <param name="page">The page directory.</param>
    /// <returns>The corresponding bit in CodingMethods.</returns>
    /// <exception cref="InvalidDataException">The page's compression or options are invalid.</exception>
    private static uint ReadCoding(TiffFaxDirectory page)
    {
        var compression = page.ReadScalar(TiffFaxTag.Compression, TiffFaxField.Short);
        if (compression == Group4Compression && page.ReadScalar(TiffFaxTag.T6Options, TiffFaxField.Long) == 0)
        {
            return ModifiedModifiedRead;
        }

        if (compression == Group3Compression && page.ReadScalar(TiffFaxTag.T4Options, TiffFaxField.Long) is uint options
            && (options & T4Uncompressed) == 0)
        {
            return (options & TwoDimensional) == 0 ? ModifiedHuffman : ModifiedRead;
        }

        throw new InvalidDataException("Invalid TIFF-FX compression or options for a black-and-white page.");
    }

    /// <summary>Checks that the optional compression summary agrees with the page.</summary>
    /// <param name="page">The page directory.</param>
    /// <param name="global">The optional global fax parameters.</param>
    /// <param name="coding">The page's bit in CodingMethods.</param>
    /// <exception cref="InvalidDataException">The summary excludes the page's compression.</exception>
    private static void ValidateCodingSummary(TiffFaxDirectory page, TiffFaxDirectory global, uint coding)
    {
        var methods = page.ReadScalar(TiffFaxTag.CodingMethods, TiffFaxField.Long)
            ?? global.ReadScalar(TiffFaxTag.CodingMethods, TiffFaxField.Long);
        if (methods is uint flags && (flags & (coding | UnspecifiedCoding)) == 0)
        {
            throw new InvalidDataException("TIFF-FX CodingMethods does not include the page's compression.");
        }
    }

    /// <summary>Checks that the strip tables cover the page and point inside the file.</summary>
    /// <param name="page">The page directory.</param>
    /// <param name="height">The number of rows in the page.</param>
    /// <param name="cancellationToken">Cancels the strip scan.</param>
    /// <returns>The number of strips.</returns>
    /// <exception cref="InvalidDataException">The strip geometry or ranges are invalid.</exception>
    private static uint ValidateStrips(TiffFaxDirectory page, uint height, CancellationToken cancellationToken)
    {
        var rows = page.ReadRowsPerStrip();
        if (rows == 0)
        {
            throw new InvalidDataException("Invalid TIFF-FX RowsPerStrip field.");
        }

        var count = ((height - 1) / rows) + 1;
        var offsets = page.ReadNumbers(TiffFaxTag.StripOffsets, count);
        var lengths = page.ReadNumbers(TiffFaxTag.StripByteCounts, count);
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            page.ValidateStrip(offsets.At(index), lengths.At(index));
        }

        return count;
    }

    /// <summary>Applies the additional layout restrictions of an explicit Profile S declaration.</summary>
    /// <param name="page">The page directory.</param>
    /// <param name="coding">The page's bit in CodingMethods.</param>
    /// <param name="strips">The number of strips.</param>
    /// <exception cref="InvalidDataException">The page does not meet the Profile S requirements.</exception>
    private static void ValidateMinimalProfile(TiffFaxDirectory page, uint coding, uint strips)
    {
        var fillOrder = page.ReadScalar(TiffFaxTag.FillOrder, TiffFaxField.Short);
        var photometric = page.ReadScalar(TiffFaxTag.PhotometricInterpretation, TiffFaxField.Short);
        if (!page.IsLittleEndian || coding != ModifiedHuffman || strips != 1 || fillOrder != LeastSignificantFirst || photometric != 0)
        {
            throw new InvalidDataException("The page's byte order, coding, strips, or samples violate TIFF-FX Profile S.");
        }
    }
}
