// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.TiffFax;

namespace HyperCodecs.Tests;

/// <summary>Checks that the offsets of a written TIFF-FX directory stay inside the classic TIFF range.</summary>
public sealed class TiffFaxWriteDirectoryLayoutTests
{
    /// <summary>Checks that a document that runs past the largest offset is refused, whether or not another page follows.</summary>
    /// <param name="stripLength">The length of the strip.</param>
    /// <param name="pageCount">The number of pages in the document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(0, 2)]
    public async Task GetNextOffset_PastTheLargestOffset_Throws(int stripLength, int pageCount)
    {
        const uint Offset = uint.MaxValue - TiffFaxWriteDirectory.PageMetadataBytes;
        var layout = new TiffFaxWriteDirectoryLayout(Offset, stripLength, 0, pageCount, false);
        await Assert.That(() => layout.GetNextOffset()).Throws<InvalidOperationException>();
    }

    /// <summary>Checks that the last page links to nothing and an earlier page links to the next even offset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetNextOffset_WithinRange_LinksToTheNextEvenOffset()
    {
        const uint Offset = 100;
        const int StripLength = 3;
        const int Pages = 2;
        const uint Expected = Offset + TiffFaxWriteDirectory.PageMetadataBytes + StripLength + 1;
        var first = new TiffFaxWriteDirectoryLayout(Offset, StripLength, 0, Pages, false);
        var last = new TiffFaxWriteDirectoryLayout(Offset, StripLength, 1, Pages, false);
        await Assert.That(first.GetNextOffset()).IsEqualTo(Expected);
        await Assert.That(last.GetNextOffset()).IsEqualTo(0U);
    }
}
