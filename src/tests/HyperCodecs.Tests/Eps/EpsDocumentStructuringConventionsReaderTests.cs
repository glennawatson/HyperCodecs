// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Eps;
using static HyperCodecs.Tests.Eps.EpsTestFile;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks how the outer document comments are read and refused.</summary>
public sealed class EpsDocumentStructuringConventionsReaderTests
{
    /// <summary>The bounding box that the tests expect to read.</summary>
    private const string Box = "%%BoundingBox: 1 2 3 4";

    /// <summary>The comment that ends the header.</summary>
    private const string EndComments = "%%EndComments";

    /// <summary>Gets the bounds written by <see cref="Box"/>.</summary>
    private static EpsBounds ExpectedBounds => new(1, 0x02, 0x03, 0x04);

    /// <summary>Refuses a file whose first line is not an EPS header.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MissingHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Text("%!PS-Adobe-3.0", Box);

        await Assert.That(() => EpsDocumentStructuringConventionsReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses documents with an unclosed scope, a stray scope end, no box, or two previews.</summary>
    /// <param name="line">The comment line that damages the document.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("%%BeginDocument: inner.eps")]
    [Arguments("%%EndDocument")]
    [Arguments("%%EndFile")]
    [Arguments("%%EndResource")]
    public async Task Read_UnbalancedScope_ThrowsInvalidData(string line, CancellationToken cancellationToken)
    {
        var source = Text(Header, Box, EndComments, line);

        await Assert.That(() => EpsDocumentStructuringConventionsReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a document that never declares a bounding box.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoBoundingBox_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Text(Header, EndComments);

        await Assert.That(() => EpsDocumentStructuringConventionsReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a second preview.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TwoPreviews_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Text(Header, Box, EndComments, "%%BeginPreview: 1 1 8 1", "%00", "%%EndPreview", "%%BeginPreview: 1 1 8 1", "%00", "%%EndPreview");

        await Assert.That(() => EpsDocumentStructuringConventionsReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses bounding boxes that conflict with each other.</summary>
    /// <param name="first">The first comment.</param>
    /// <param name="second">The second comment.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Box, Box)]
    [Arguments(Box, "%%BoundingBox: (atend)")]
    [Arguments("%%BoundingBox: (atend)", "%%BoundingBox: (atend)")]
    [Arguments("%%BoundingBox: (atend)", Box)]
    public async Task Read_ConflictingBoundingBoxes_ThrowsInvalidData(string first, string second, CancellationToken cancellationToken)
    {
        var source = Text(Header, first, second, EndComments);

        await Assert.That(() => EpsDocumentStructuringConventionsReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses bounding boxes that are incomplete, reversed or too large to measure.</summary>
    /// <param name="arguments">The bounding box arguments.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0 0 1")]
    [Arguments("0 0 1 1 1")]
    [Arguments("x 0 1 1")]
    [Arguments("5 0 1 1")]
    [Arguments("0 5 1 1")]
    [Arguments("-1 0 2147483647 1")]
    [Arguments("0 -1 1 2147483647")]
    public async Task Read_InvalidBoundingBox_ThrowsInvalidData(string arguments, CancellationToken cancellationToken)
    {
        var source = Text(Header, $"%%BoundingBox: {arguments}", EndComments);

        await Assert.That(() => EpsDocumentStructuringConventionsReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Ignores a bounding box that appears after the header comments.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_BoundingBoxAfterTheHeader_KeepsTheHeaderBox(CancellationToken cancellationToken)
    {
        var source = Text(Header, Box, EndComments, "%%BoundingBox: 9 9 9 9");

        await Assert.That(EpsDocumentStructuringConventionsReader.Read(source, cancellationToken).Bounds).IsEqualTo(ExpectedBounds);
    }

    /// <summary>Stops reading at the end marker and ignores what follows it.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EndMarker_IgnoresTheRest(CancellationToken cancellationToken)
    {
        var source = Text(Header, Box, EndComments, "%%EOF", "%%BeginDocument: never closed");

        await Assert.That(EpsDocumentStructuringConventionsReader.Read(source, cancellationToken).Bounds).IsEqualTo(ExpectedBounds);
    }

    /// <summary>Skips counted data by lines or by bytes before looking for more comments.</summary>
    /// <param name="begin">The begin comment.</param>
    /// <param name="body">The data that the comment counts.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("%%BeginData: 2 Lines", "%%BoundingBox: 9 9 9 9\n%%EndDocument")]
    [Arguments("%%BeginData: 2 Hex Lines", "%%BoundingBox: 9 9 9 9\n%%EndDocument")]
    [Arguments("%%BeginData: 2 Lines Hex", "%%BoundingBox: 9 9 9 9\n%%EndDocument")]
    [Arguments("%%BeginBinary: 5", "%%Eo\n")]
    [Arguments("%%BeginData: 5 Binary Bytes", "%%EO\n")]
    public async Task Read_CountedData_SkipsTheData(string begin, string body, CancellationToken cancellationToken)
    {
        var source = Text(Header, Box, EndComments, begin, body, "%%EndData");

        await Assert.That(EpsDocumentStructuringConventionsReader.Read(source, cancellationToken).Bounds).IsEqualTo(ExpectedBounds);
    }

    /// <summary>Refuses counted data that is negative, longer than the file, or short of lines.</summary>
    /// <param name="begin">The begin comment.</param>
    /// <param name="body">The text after the comment.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("%%BeginData: -1 Lines", "x")]
    [Arguments("%%BeginData: 99 Lines", "x")]
    [Arguments("%%BeginData: 3 Lines", "a\nb")]
    public async Task Read_BadCountedData_ThrowsInvalidData(string begin, string body, CancellationToken cancellationToken)
    {
        var source = Text(Header, Box, EndComments, begin, body);

        await Assert.That(() => EpsDocumentStructuringConventionsReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a cancelled token stops the scan.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Cancelled_ThrowsOperationCanceled()
    {
        var source = Text(Header, Box, EndComments);
        var token = new CancellationToken(canceled: true);

        await Assert.That(() => EpsDocumentStructuringConventionsReader.Read(source, token)).Throws<OperationCanceledException>();
    }
}
