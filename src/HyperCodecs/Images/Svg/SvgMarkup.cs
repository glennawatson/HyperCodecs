// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Xml;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Svg;

/// <summary>Opens a forward-only SVG or SVGZ XML stream.</summary>
internal static class SvgMarkup
{
    /// <summary>The SVG vocabulary namespace.</summary>
    internal const string Namespace = "http://www.w3.org/2000/svg";

    /// <summary>The gzip signature in little-endian byte order.</summary>
    private const ushort GzipSignature = 0x8B1F;

    /// <summary>The length above which XmlReader uses larger buffers for seekable inputs.</summary>
    private const int LargeXmlThreshold = 64 * 1024;

    /// <summary>The settings for local, forward-only XML reads.</summary>
    private static readonly XmlReaderSettings Settings = new()
    {
        CloseInput = true,
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Opens the document and positions its reader on the SVG root.</summary>
    /// <param name="source">The encoded SVG or SVGZ.</param>
    /// <param name="cancellationToken">Cancels forward reads.</param>
    /// <returns>The owned cursor positioned on the root.</returns>
    /// <exception cref="InvalidDataException">The document does not have an SVG root.</exception>
    internal static SvgXmlCursor Open(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        var compressed = source.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16LittleEndian(source.Span) == GzipSignature;

        // Use the smaller sequential parser buffers for large XML. GZipStream already reads sequentially.
        var input = !compressed && source.Length > LargeXmlThreshold ? new MemoryInputStream(source) : MemoryInput.Open(source);
        XmlReader? reader = null;
        try
        {
            if (compressed)
            {
                input = new GZipStream(input, CompressionMode.Decompress);
            }

            reader = XmlReader.Create(input, Settings);
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "svg" || reader.NamespaceURI != Namespace)
            {
                throw new InvalidDataException("Expected an SVG document with an SVG root element.");
            }

            return new(reader, cancellationToken);
        }
        catch
        {
            if (reader is null)
            {
                input.Dispose();
            }
            else
            {
                reader.Dispose();
            }

            throw;
        }
    }
}
