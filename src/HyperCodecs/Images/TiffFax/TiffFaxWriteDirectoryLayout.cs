// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.TiffFax;

/// <summary>Describes the file-relative addresses of one compressed page.</summary>
/// <param name="Offset">The file offset of the page's directory.</param>
/// <param name="StripLength">The encoded byte count before any alignment padding.</param>
/// <param name="PageIndex">The zero-based page number.</param>
/// <param name="PageCount">The total number of pages in the document.</param>
/// <param name="Minimal">Whether the document uses Profile S coding.</param>
internal readonly record struct TiffFaxWriteDirectoryLayout(uint Offset, int StripLength, int PageIndex, int PageCount, bool Minimal)
{
    /// <summary>Gets the validated file offset of the horizontal density field.</summary>
    internal uint HorizontalOffset => Offset + TiffFaxWriteDirectory.DirectoryBytes;

    /// <summary>Gets the validated file offset of the vertical density field.</summary>
    internal uint VerticalOffset => HorizontalOffset + TiffFaxWriteDirectory.RationalBytes;

    /// <summary>Gets the validated file offset of the encoded strip.</summary>
    internal uint StripOffset => Offset + TiffFaxWriteDirectory.PageMetadataBytes;

    /// <summary>Gets the exclusive byte position of the compressed strip before word alignment.</summary>
    internal ulong StripEnd => (ulong)Offset + TiffFaxWriteDirectory.PageMetadataBytes + (uint)StripLength;

    /// <summary>Validates this page's offsets and returns the next directory link.</summary>
    /// <returns>The word-aligned next offset, or zero on the last page.</returns>
    /// <exception cref="InvalidOperationException">The current page exceeds the classic TIFF offset range.</exception>
    internal uint GetNextOffset()
    {
        var end = StripEnd;
        var next = PageIndex + 1 == PageCount ? 0 : end + (end & 1);
        if (end > uint.MaxValue || next > uint.MaxValue)
        {
            throw new InvalidOperationException("The TIFF-FX document exceeds the classic TIFF offset range.");
        }

        return (uint)next;
    }
}
