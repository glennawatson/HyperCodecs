// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks forward reading, local references and XML validation without a retained document.</summary>
public sealed class SvgStreamingTests
{
    /// <summary>Gets a document with forward references, duplicate IDs and excluded foreign markup.</summary>
    private static ReadOnlySpan<byte> ForwardReference =>
        """
        <s:svg xmlns:s="http://www.w3.org/2000/svg" xmlns:x="http://www.w3.org/1999/xlink" xmlns:f="urn:test">
          <f:svg><s:rect id="shape" width="1" height="1" fill="blue"/></f:svg>
          <s:use x:href="#shape"/>
          <s:defs><s:rect id="shape" width="1" height="1" fill="red"/><s:rect id="shape" width="1" height="1" fill="blue"/></s:defs>
          <s:use href="#shape" x="1"/>
        </s:svg>
        """u8;

    /// <summary>Checks both replay directions with namespaces, duplicate IDs and foreign markup.</summary>
    /// <param name="utf16">Whether the XML uses UTF-16 rather than UTF-8.</param>
    /// <param name="compressed">Whether the XML is wrapped in gzip.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task that completes when both references paint red.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task Render_ReferencesAcrossNamespacesAndEncodings_UsesFirstDefinition(bool utf16, bool compressed, CancellationToken cancellationToken)
    {
        const int Width = 2;
        var size = new ImageSize(Width, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var encoded = Encode(utf16, compressed);
        SvgRenderer.Render(encoded, size, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("FF0000FFFF0000FF");
    }

    /// <summary>Checks that malformed XML is rejected even after content that needs no further painting.</summary>
    /// <param name="suffix">The invalid trailing markup.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task that completes when the XML error is reported.</returns>
    [Test]
    [Arguments("</mismatch>")]
    [Arguments("</svg><svg/>")]
    public async Task Render_MalformedTail_ThrowsInvalidData(string suffix, CancellationToken cancellationToken)
    {
        var input = Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" display="none"><g/>{suffix}""");
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => SvgRenderer.Render(input, new(1, 1), pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a reader without a valid SVG root is rejected.</summary>
    /// <param name="document">The XML, without a valid root in the SVG namespace.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task that completes when the document is rejected.</returns>
    [Test]
    [Arguments("")]
    [Arguments("<svg/>")]
    [Arguments("""<rect xmlns="http://www.w3.org/2000/svg"/>""")]
    public async Task Render_MissingSvgRoot_ThrowsInvalidData(string document, CancellationToken cancellationToken)
    {
        var input = Encoding.UTF8.GetBytes(document);
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => SvgRenderer.Render(input, new(1, 1), pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that forward-only reads still reach geometry after several parser buffers of text.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task that completes when the rectangle is painted.</returns>
    [Test]
    public async Task Render_LargeDescription_PaintsFollowingGeometry(CancellationToken cancellationToken)
    {
        const int DescriptionLength = 96 * 1024;
        var description = new string('x', DescriptionLength);
        var input = Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg"><desc>{description}</desc><rect width="1" height="1" fill="red"/></svg>""");
        var pixels = new byte[ImageSize.PixelBytes];
        SvgRenderer.Render(input, new(1, 1), pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("FF0000FF");
    }

    /// <summary>Checks that validating skipped rendering still enforces the XML depth limit.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task that completes when the depth error is reported.</returns>
    [Test]
    public async Task Render_HiddenTreeBeyondDepthLimit_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int Depth = 129;
        var document = new StringBuilder("""<svg xmlns="http://www.w3.org/2000/svg" display="none">""");
        for (var level = 0; level < Depth; level++)
        {
            _ = document.Append("<g>");
        }

        for (var level = 0; level < Depth; level++)
        {
            _ = document.Append("</g>");
        }

        _ = document.Append("</svg>");
        var input = Encoding.UTF8.GetBytes(document.ToString());
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => SvgRenderer.Render(input, new(1, 1), pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the XML cursor accepts non-array memory on both frameworks.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task that completes when the reference paints the expected raster.</returns>
    [Test]
    public async Task Render_CustomMemoryWithForwardReference_ReadsSvg(CancellationToken cancellationToken)
    {
        using var input = new TestMemory(Encode(utf16: false, compressed: false));
        const int Width = 2;
        var size = new ImageSize(Width, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(input.Memory, size, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("FF0000FFFF0000FF");
    }

    /// <summary>Encodes the test document with the chosen text encoding and compression.</summary>
    /// <param name="utf16">Whether to encode UTF-16.</param>
    /// <param name="compressed">Whether to compress using gzip.</param>
    /// <returns>The encoded input.</returns>
    private static byte[] Encode(bool utf16, bool compressed)
    {
        var xml = utf16
            ? Encoding.Unicode.GetBytes("""<?xml version="1.0" encoding="utf-16"?>""" + Encoding.UTF8.GetString(ForwardReference))
            : ForwardReference.ToArray();
        if (!compressed)
        {
            return xml;
        }

        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionMode.Compress, leaveOpen: true))
        {
            gzip.Write(xml);
        }

        return output.ToArray();
    }

    /// <summary>Exposes the test image as memory without disclosing its backing array.</summary>
    /// <param name="bytes">The encoded image.</param>
    private sealed class TestMemory(byte[] bytes) : MemoryManager<byte>
    {
        /// <inheritdoc />
        public override Span<byte> GetSpan() => bytes;

        /// <inheritdoc />
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Unpin()
        {
            // The test memory cannot be pinned.
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            // The managed input does not own resources.
        }
    }
}
