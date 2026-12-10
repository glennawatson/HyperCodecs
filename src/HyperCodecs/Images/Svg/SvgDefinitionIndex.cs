// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>Collects definition ranges and inherited styles during a forward XML scan.</summary>
internal sealed class SvgDefinitionIndex : IDisposable
{
    /// <summary>The starting presentation state for reference targets.</summary>
    private static readonly SvgDefinitionStyle Initial = new(true, false, SvgStyle.Initial.Color);

    /// <summary>The presentation state and indexed identifier at each open depth.</summary>
    private readonly DefinitionFrame[] _frames = ArrayPool<DefinitionFrame>.Shared.Rent(SvgXmlCursor.MaximumDepth + 1);

    /// <summary>Whether the ancestry buffer has been returned.</summary>
    private int _disposed;

    /// <summary>Gets the first definition of each identifier.</summary>
    internal Dictionary<string, SvgDefinition> Entries { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Indexes references when there is no stylesheet scan to share.</summary>
    /// <param name="source">The encoded SVG or SVGZ document.</param>
    /// <param name="reads">The render's shared reader settings and kept text.</param>
    /// <param name="cancellationToken">Cancels reading the index.</param>
    /// <returns>The local reference map.</returns>
    internal static Dictionary<string, SvgDefinition> Read(ReadOnlyMemory<byte> source, SvgRenderReads reads, CancellationToken cancellationToken)
    {
        using var cursor = SvgMarkup.Open(source, reads, cancellationToken);
        using var index = new SvgDefinitionIndex();
        index.Record(cursor);
        while (cursor.Read())
        {
            index.Record(cursor);
        }

        return index.Entries;
    }

    /// <summary>Returns the ancestry buffer without retaining attribute strings.</summary>
    void IDisposable.Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        ArrayPool<DefinitionFrame>.Shared.Return(_frames, clearArray: true);
    }

    /// <summary>Records a definition at a start tag or closes its indexed range.</summary>
    /// <param name="cursor">The cursor after a successful read.</param>
    internal void Record(SvgXmlCursor cursor)
    {
        if (cursor.NodeType == XmlNodeType.Element)
        {
            RecordStart(cursor, cursor.Position);
            return;
        }

        if (cursor.NodeType == XmlNodeType.EndElement && _frames[cursor.Depth].Identifier is { } identifier)
        {
            Entries[identifier] = Entries[identifier] with { End = cursor.Position };
        }
    }

    /// <summary>Stores the inherited style and the first occurrence of a local identifier.</summary>
    /// <param name="element">The opening tag.</param>
    /// <param name="position">The tag's position in the replay stream.</param>
    private void RecordStart(SvgXmlCursor element, int position)
    {
        var hasIdentifier = element.TryAttribute("id", out var identifier);
        if (!hasIdentifier && element.IsEmptyElement)
        {
            return;
        }

        var depth = element.Depth;
        var parent = depth == 0 ? Initial : _frames[depth - 1].Style;
        var style = parent.Read(element);

        // The key string is made only for an identifier seen for the first time; a repeated one adds nothing.
        var lookup = Entries.GetAlternateLookup<ReadOnlySpan<char>>();
        var added = hasIdentifier && lookup.TryAdd(identifier.Span, new(element.LocalName, position, position, style));
        _frames[depth] = new(style, added && lookup.TryGetValue(identifier.Span, out var key, out _) ? key : null);
    }

    /// <summary>Stores metadata for one open tag.</summary>
    /// <param name="Style">The inherited presentation state.</param>
    /// <param name="Identifier">The identifier to close at the matching end tag, if any.</param>
    private readonly record struct DefinitionFrame(SvgDefinitionStyle Style, string? Identifier);
}
