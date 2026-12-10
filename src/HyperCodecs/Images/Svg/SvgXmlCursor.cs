// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>
/// Reads one SVG document stream without retaining elements. Attribute and text values are copied out of System.Xml with
/// <see cref="XmlReader.ReadValueChunk"/> into pooled blocks rather than strings; a value stays valid until the cursor moves.
/// </summary>
/// <param name="reader">The owned XML reader on the root element.</param>
/// <param name="reads">The render's shared reader settings and kept text.</param>
/// <param name="cancellationToken">Cancels forward reads, including discarded subtrees.</param>
[DebuggerDisplay("SvgXmlCursor {reader.LocalName} at depth {reader.Depth}")]
internal sealed class SvgXmlCursor(XmlReader reader, SvgRenderReads reads, CancellationToken cancellationToken) : IDisposable
{
    /// <summary>The maximum supported SVG element depth.</summary>
    internal const int MaximumDepth = 128;

    /// <summary>The first length of the selector ancestry text.</summary>
    private const int PathTextLength = 256;

    /// <summary>The values read from the current node, in a store the render reuses once this cursor closes.</summary>
    private readonly SvgTextBlocks _text = reads.TakeValues();

    /// <summary>One once the value store has gone back to the render, so a second dispose cannot return it twice.</summary>
    private int _closed;

    /// <summary>The open element ancestry rented only while matching local CSS.</summary>
    private SvgCssElement[]? _stylePath;

    /// <summary>The ids and classes of the open ancestry, stacked by depth.</summary>
    private char[]? _pathText;

    /// <summary>The end of each depth's text in <see cref="_pathText"/>.</summary>
    private int[]? _pathEnds;

    /// <summary>The first source depth visible to a shadow-tree selector.</summary>
    private int _styleBase;

    /// <summary>The current element's style attribute, once read.</summary>
    private ReadOnlyMemory<char> _inlineStyle;

    /// <summary>Whether <see cref="_inlineStyle"/> holds the current element's style attribute.</summary>
    private bool _inlineStyleRead;

    /// <summary>Gets what the render's readers share, which a cursor opened for a reference reuses.</summary>
    internal SvgRenderReads Reads => reads;

    /// <summary>Gets the render's store for text that must outlive its element.</summary>
    internal SvgTextBlocks Kept => reads.Text;

    /// <summary>Gets the local name of the current node.</summary>
    internal string LocalName => reader.LocalName;

    /// <summary>Gets the namespace of the current node.</summary>
    internal string NamespaceUri => reader.NamespaceURI;

    /// <summary>Gets the depth of the current node.</summary>
    internal int Depth => reader.Depth;

    /// <summary>Gets a value indicating whether the current element has no content.</summary>
    internal bool IsEmptyElement => reader.IsEmptyElement;

    /// <summary>Gets the type of the current node.</summary>
    internal XmlNodeType NodeType => reader.NodeType;

    /// <summary>Gets the zero-based position of the most recent retained start tag.</summary>
    internal int Position { get; private set; }

    /// <summary>Gets the selector ancestry ending at the current start tag.</summary>
    internal ReadOnlySpan<SvgCssElement> StylePath => _stylePath is { } path ? path.AsSpan(0, reader.Depth - _styleBase + 1) : [];

    /// <summary>Gets the current element's style attribute, read once per element.</summary>
    internal ReadOnlyMemory<char> InlineStyle
    {
        get
        {
            if (!_inlineStyleRead)
            {
                _inlineStyle = Attribute("style");
                _inlineStyleRead = true;
            }

            return _inlineStyle;
        }
    }

    /// <summary>Closes the underlying XML and image streams and gives back the pooled text.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        try
        {
            reader.Dispose();
        }
        finally
        {
            reads.ReturnValues(_text);
            ReturnStylePath();
        }
    }

    /// <summary>Reads an attribute of the current element.</summary>
    /// <param name="name">The attribute's local name, without a namespace.</param>
    /// <param name="value">Receives the value, valid until the cursor moves.</param>
    /// <returns>True when the element has the attribute.</returns>
    internal bool TryAttribute(string name, out ReadOnlyMemory<char> value)
    {
        if (!reader.MoveToAttribute(name))
        {
            value = default;
            return false;
        }

        value = _text.Append(reader);
        _ = reader.MoveToElement();
        return true;
    }

    /// <summary>Reads a namespaced attribute of the current element.</summary>
    /// <param name="name">The attribute's local name.</param>
    /// <param name="namespaceUri">The attribute's namespace.</param>
    /// <param name="value">Receives the value, valid until the cursor moves.</param>
    /// <returns>True when the element has the attribute.</returns>
    internal bool TryAttribute(string name, string namespaceUri, out ReadOnlyMemory<char> value)
    {
        if (!reader.MoveToAttribute(name, namespaceUri))
        {
            value = default;
            return false;
        }

        value = _text.Append(reader);
        _ = reader.MoveToElement();
        return true;
    }

    /// <summary>Reads an attribute of the current element, or empty text when it is absent.</summary>
    /// <param name="name">The attribute's local name, without a namespace.</param>
    /// <returns>The value, valid until the cursor moves.</returns>
    internal ReadOnlyMemory<char> Attribute(string name) => TryAttribute(name, out var value) ? value : default;

    /// <summary>Moves to the next attribute of the current element.</summary>
    /// <returns>True when another attribute remains.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool MoveToNextAttribute() => reader.MoveToNextAttribute();

    /// <summary>Returns from an attribute to its element.</summary>
    internal void MoveToElement() => _ = reader.MoveToElement();

    /// <summary>Reads the value of the current attribute, text or CDATA node.</summary>
    /// <returns>The value, valid until the cursor moves.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlyMemory<char> Value() => _text.Append(reader);

    /// <summary>Adds the value of the current text or CDATA node to text in the render's store, keeping them contiguous.</summary>
    /// <param name="text">The text most recently kept, or empty text.</param>
    /// <returns>The joined text, valid until the render ends.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlyMemory<char> KeepValue(ReadOnlyMemory<char> text) => reads.Text.Extend(text, reader);

    /// <summary>Begins retaining selector ancestry at the document or instance root.</summary>
    internal void TrackStyles()
    {
        _styleBase = reader.Depth;
        var length = MaximumDepth - _styleBase + 1;
        _stylePath = ArrayPool<SvgCssElement>.Shared.Rent(length);
        _pathEnds = ArrayPool<int>.Shared.Rent(length);
        _pathText = ArrayPool<char>.Shared.Rent(PathTextLength);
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
        _text.Reset();
        _inlineStyleRead = false;
        _inlineStyle = default;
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

    /// <summary>Gives a slice of the old ancestry text the same place in the new one.</summary>
    /// <param name="text">The slice of the old buffer.</param>
    /// <param name="next">The new buffer.</param>
    /// <returns>The slice of the new buffer.</returns>
    private static ReadOnlyMemory<char> Repoint(ReadOnlyMemory<char> text, char[] next) =>
        !text.IsEmpty && MemoryMarshal.TryGetArray(text, out var segment) ? next.AsMemory(segment.Offset, segment.Count) : default;

    /// <summary>Gives back the selector ancestry buffers.</summary>
    private void ReturnStylePath()
    {
        if (_stylePath is { } path)
        {
            _stylePath = null;
            ArrayPool<SvgCssElement>.Shared.Return(path, clearArray: true);
        }

        if (_pathEnds is { } ends)
        {
            _pathEnds = null;
            ArrayPool<int>.Shared.Return(ends);
        }

        if (_pathText is not { } text)
        {
            return;
        }

        _pathText = null;
        ArrayPool<char>.Shared.Return(text);
    }

    /// <summary>Records the current element's selector names, replacing the text of this depth and any deeper one.</summary>
    /// <param name="path">The document's bounded selector ancestry.</param>
    private void RecordStyleElement(SvgCssElement[] path)
    {
        var depth = reader.Depth - _styleBase;
        var ends = _pathEnds!;
        var identifier = AppendPathValue("id", depth == 0 ? 0 : ends[depth - 1], depth);
        var classes = AppendPathValue("class", identifier.End, depth);
        ends[depth] = classes.End;
        var text = _pathText!;
        path[depth] = new(reader.LocalName, identifier.Slice(text), classes.Slice(text), reader.Depth == 0);
    }

    /// <summary>Copies an attribute into the ancestry text after the open ancestors' text.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="start">The first free character.</param>
    /// <param name="depth">The depth being recorded; shallower entries stay live.</param>
    /// <returns>The value's place in the ancestry text, empty when the attribute is absent.</returns>
    private SvgTextRange AppendPathValue(string name, int start, int depth)
    {
        if (!reader.MoveToAttribute(name))
        {
            return new(start, start);
        }

        var end = start;
        while (true)
        {
            var text = _pathText!;
            if (end == text.Length)
            {
                GrowPathText(end, depth);
                text = _pathText!;
            }

            var read = reader.ReadValueChunk(text, end, text.Length - end);
            if (read == 0)
            {
                _ = reader.MoveToElement();
                return new(start, end);
            }

            end += read;
        }
    }

    /// <summary>Moves the ancestry text to a larger buffer and points the open ancestors at it.</summary>
    /// <param name="used">The characters in use.</param>
    /// <param name="depth">The number of open ancestors to repoint.</param>
    private void GrowPathText(int used, int depth)
    {
        var previous = _pathText!;
        var next = ArrayPool<char>.Shared.Rent(previous.Length << 1);
        previous.AsSpan(0, used).CopyTo(next);
        var path = _stylePath!;
        for (var index = 0; index < depth; index++)
        {
            var entry = path[index];
            path[index] = entry with { Identifier = Repoint(entry.Identifier, next), Classes = Repoint(entry.Classes, next) };
        }

        _pathText = next;
        ArrayPool<char>.Shared.Return(previous);
    }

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
