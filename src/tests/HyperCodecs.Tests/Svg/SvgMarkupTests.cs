// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Svg.SvgTestFile;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks how the document is opened and what roots it accepts.</summary>
public sealed class SvgMarkupTests
{
    /// <summary>The gzip signature followed by bytes that are not a gzip stream.</summary>
    private static readonly byte[] DamagedGzip = [0x1F, 0x8B, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>Renders a compressed document.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CompressedDocument_DrawsTheShape(CancellationToken cancellationToken)
    {
        var source = Compress(Document("<rect width=\"16\" height=\"16\" fill=\"red\"/>"));

        await Assert.That(At(RenderBytes(source, Side, Side, cancellationToken), 1, 1)).IsEqualTo(Red);
    }

    /// <summary>Refuses a gzip stream that is damaged.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_DamagedGzip_ThrowsInvalidData(CancellationToken cancellationToken) =>
        await Assert.That(() => RenderBytes(DamagedGzip, Side, Side, cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Refuses roots that are not SVG elements in the SVG namespace.</summary>
    /// <param name="document">The document text.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<svg/>")]
    [Arguments("<html xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [Arguments("<!-- only a comment -->")]
    public async Task Render_WrongRoot_ThrowsInvalidData(string document, CancellationToken cancellationToken) =>
        await Assert.That(() => RenderDocument(document, Side, Side, cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Refuses a cancelled token before reading.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Cancelled_ThrowsOperationCanceled()
    {
        var token = new CancellationToken(canceled: true);

        await Assert.That(() => RenderDocument(Document(string.Empty), Side, Side, token)).Throws<OperationCanceledException>();
    }
}
