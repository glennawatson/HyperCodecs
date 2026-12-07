// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.TiffFax;

/// <summary>Writes complete monochrome TIFF-FX pages to a forward-only writer.</summary>
internal static class TiffFaxEncoder
{
    /// <summary>The maximum byte count copied to the destination in one cancellable step.</summary>
    private const int CopyChunkBytes = 16_384;

    /// <summary>Validates the complete input, then writes the pages in increasing directory order.</summary>
    /// <param name="pages">Exactly one packed bilevel bitmap per page.</param>
    /// <param name="profile">The coding profile for every strip.</param>
    /// <param name="destination">The destination for the TIFF header and pages.</param>
    /// <param name="cancellationToken">Cancels validation, compression, and output.</param>
    internal static void Encode(ReadOnlySpan<TiffFaxPageSource> pages, TiffFaxProfile profile, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var minimal = profile == TiffFaxProfile.Minimal;
        ValidatePages(pages, profile, minimal, cancellationToken);
        using var strip = new FaxPayloadBuffer();
        TiffFaxWriteDirectory.WriteHeader(destination);
        uint offset = TiffFaxInput.HeaderLength;
        for (var index = 0; index < pages.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = pages[index];
            Compress(page, minimal, strip, cancellationToken);
            var layout = new TiffFaxWriteDirectoryLayout(offset, strip.WrittenSpan.Length, index, pages.Length, minimal);
            offset = layout.GetNextOffset();
            TiffFaxWriteDirectory.WritePage(destination, page, layout, offset);
            ImageBufferWrites.Write(strip.WrittenSpan, destination, CopyChunkBytes, cancellationToken);
            WriteAlignmentPadding(layout, offset, destination);
        }
    }

    /// <summary>Rejects invalid input before appending the TIFF header.</summary>
    /// <param name="pages">The pages and their density.</param>
    /// <param name="profile">The requested write profile.</param>
    /// <param name="minimal">Whether to enforce Profile S restrictions.</param>
    /// <param name="cancellationToken">Cancels validation between pages.</param>
    /// <exception cref="ArgumentOutOfRangeException">The profile, page count, or page geometry cannot be represented.</exception>
    private static void ValidatePages(ReadOnlySpan<TiffFaxPageSource> pages, TiffFaxProfile profile, bool minimal, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan((int)profile, (int)TiffFaxProfile.Minimal, nameof(profile));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)profile, (int)TiffFaxProfile.Extended, nameof(profile));
        ArgumentOutOfRangeException.ThrowIfZero(pages.Length, nameof(pages));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pages.Length, (int)ushort.MaxValue, nameof(pages));
        foreach (var page in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidatePage(page, minimal);
        }
    }

    /// <summary>Checks the fax paper size, raster length, and decodeable dimensions.</summary>
    /// <param name="page">The source and geometry for this page.</param>
    /// <param name="minimal">Whether Profile S limits apply.</param>
    /// <exception cref="ArgumentOutOfRangeException">The resolution, size or pixels do not match the selected profile.</exception>
    private static void ValidatePage(in TiffFaxPageSource page, bool minimal)
    {
        var (pixels, size, horizontal, vertical) = page;
        if (!TiffFaxResolution.IsInchResolution((uint)size.Width, horizontal, vertical, minimal))
        {
            throw new ArgumentOutOfRangeException(nameof(page), "The page width and sampling density do not match the selected TIFF-FX profile.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(page));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, int.MaxValue / ImageSize.PixelBytes / size.Width, nameof(page));
        var length = (size.Width / FaxBits.BitsPerByte) * size.Height;
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, length, nameof(page));
    }

    /// <summary>Resets and fills the scratch buffer with one complete fax strip.</summary>
    /// <param name="page">The packed page to encode.</param>
    /// <param name="minimal">True to select T.4 at TIFF FillOrder 2; otherwise selects T.6 at FillOrder 1.</param>
    /// <param name="strip">The reusable strip buffer.</param>
    /// <param name="cancellationToken">Cancels row encoding.</param>
    private static void Compress(in TiffFaxPageSource page, bool minimal, FaxPayloadBuffer strip, CancellationToken cancellationToken)
    {
        strip.Reset();
        if (minimal)
        {
            CcittGroup3Encoder.EncodeTiffFax(page.Pixels.Span, page.Size, strip, cancellationToken);
            return;
        }

        CcittGroup4Encoder.Encode(page.Pixels.Span, page.Size, strip, cancellationToken);
    }

    /// <summary>Aligns the next directory on a word boundary without including the padding in the strip.</summary>
    /// <param name="layout">The page offsets and unpadded strip length.</param>
    /// <param name="nextOffset">The next directory's file offset, or zero on the last page.</param>
    /// <param name="destination">The document writer positioned after the strip.</param>
    private static void WriteAlignmentPadding(TiffFaxWriteDirectoryLayout layout, uint nextOffset, IBufferWriter<byte> destination)
    {
        if (nextOffset == 0 || layout.StripEnd == nextOffset)
        {
            return;
        }

        destination.GetSpan(1)[0] = 0;
        destination.Advance(1);
    }
}
