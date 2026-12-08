// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>Reads one SVG document stream without retaining elements or their attribute values.</summary>
/// <param name="reader">The owned XML reader on the root element.</param>
/// <param name="cancellationToken">Cancels forward reads, including discarded subtrees.</param>
internal sealed class SvgXmlCursor(XmlReader reader, CancellationToken cancellationToken) : IDisposable
{
    /// <summary>The maximum supported SVG element depth.</summary>
    internal const int MaximumDepth = 128;

    /// <summary>The open element ancestry rented only while matching local CSS.</summary>
    private SvgCssElement[]? _stylePath;

    /// <summary>The first source depth visible to a shadow-tree selector.</summary>
    private int _styleBase;

    /// <summary>Gets the reader at the current XML node.</summary>
    internal XmlReader Element => reader;

    /// <summary>Gets the zero-based position of the most recent retained start tag.</summary>
    internal int Position { get; private set; }

    /// <summary>Gets the selector ancestry ending at the current start tag.</summary>
    internal ReadOnlySpan<SvgCssElement> StylePath => _stylePath is { } path ? path.AsSpan(0, reader.Depth - _styleBase + 1) : [];

    /// <summary>Closes the underlying XML and image streams.</summary>
    public void Dispose()
    {
        try
        {
            reader.Dispose();
        }
        finally
        {
            if (_stylePath is { } path)
            {
                _stylePath = null;
                ArrayPool<SvgCssElement>.Shared.Return(path, clearArray: true);
            }
        }
    }

    /// <summary>Begins retaining selector ancestry at the document or instance root.</summary>
    internal void TrackStyles()
    {
        _styleBase = reader.Depth;
        _stylePath = ArrayPool<SvgCssElement>.Shared.Rent(MaximumDepth - _styleBase + 1);
        RecordStyleElement(_stylePath);
    }

    /// <summary>Moves to the next direct child, or leaves the reader at the parent's end tag.</summary>
    /// <param name="parentDepth">The nesting depth of the parent to enumerate.</param>
    /// <returns>True if a direct child remains.</returns>
    internal bool MoveToChild(int parentDepth)
    {
        do
        {
            // At the end of the document Read returns false and the depth falls to zero, which ends the loop.
            _ = Read();
            if (reader.Depth == parentDepth + 1 && reader.NodeType == XmlNodeType.Element)
            {
                return true;
            }
        }
        while (reader.Depth > parentDepth);

        return false;
    }

    /// <summary>Moves to the next supported start tag or corresponding end tag.</summary>
    /// <returns>True when the cursor reached another node.</returns>
    /// <exception cref="InvalidDataException">The document exceeds the SVG nesting limit.</exception>
    internal bool Read()
    {
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element)
            {
                return true;
            }

            if (reader.NamespaceURI != SvgMarkup.Namespace || reader.LocalName is "foreignObject" or "script")
            {
                DiscardElement();
                continue;
            }

            if (reader.Depth > MaximumDepth)
            {
                throw new InvalidDataException("The SVG contains too many levels of nested elements.");
            }

            Position++;
            if (_stylePath is { } path && reader.Depth >= _styleBase)
            {
                RecordStyleElement(path);
            }

            return true;
        }

        return false;
    }

    /// <summary>Reads the rest of the document, including trailing XML validation.</summary>
    internal void Drain()
    {
        while (Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Records the current XML selector names at the open element's depth.</summary>
    /// <param name="path">The document's bounded selector ancestry.</param>
    private void RecordStyleElement(SvgCssElement[] path) =>
        path[reader.Depth - _styleBase] = new(reader.LocalName, reader.GetAttribute("id"), reader.GetAttribute("class"), reader.Depth == 0);

    /// <summary>Advances past an unsupported element and all of its children.</summary>
    private void DiscardElement()
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        var depth = reader.Depth;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = reader.Read();
        }
        while (reader.Depth > depth);
    }
}
