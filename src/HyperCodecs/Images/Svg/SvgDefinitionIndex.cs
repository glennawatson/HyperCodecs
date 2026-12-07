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

    /// <summary>The presentation state and indexed ID at each open depth.</summary>
    private readonly DefinitionFrame[] _frames = ArrayPool<DefinitionFrame>.Shared.Rent(SvgXmlCursor.MaximumDepth + 1);

    /// <summary>Whether the ancestry buffer has been returned.</summary>
    private int _disposed;

    /// <summary>Gets the first definition of each ID.</summary>
    internal Dictionary<string, SvgDefinition> Entries { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Indexes references when there is no stylesheet scan to share.</summary>
    /// <param name="source">The encoded SVG or SVGZ document.</param>
    /// <param name="cancellationToken">Cancels reading the index.</param>
    /// <returns>The local reference map.</returns>
    internal static Dictionary<string, SvgDefinition> Read(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        using var cursor = SvgMarkup.Open(source, cancellationToken);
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
        var element = cursor.Element;
        if (element.NodeType == XmlNodeType.Element)
        {
            RecordStart(element, cursor.Position);
            return;
        }

        if (element.NodeType == XmlNodeType.EndElement && _frames[element.Depth].Id is { } id)
        {
            Entries[id] = Entries[id] with { End = cursor.Position };
        }
    }

    /// <summary>Stores the inherited style and the first occurrence of a local ID.</summary>
    /// <param name="element">The opening tag.</param>
    /// <param name="position">The tag's position in the replay stream.</param>
    private void RecordStart(XmlReader element, int position)
    {
        var id = element.GetAttribute("id");
        if (id is null && element.IsEmptyElement)
        {
            return;
        }

        var depth = element.Depth;
        var parent = depth == 0 ? Initial : _frames[depth - 1].Style;
        var style = parent.Read(element);
        var added = id is not null && Entries.TryAdd(id, new(element.LocalName, position, position, style));
        _frames[depth] = new(style, added ? id : null);
    }

    /// <summary>Stores metadata for one open tag.</summary>
    /// <param name="Style">The inherited presentation state.</param>
    /// <param name="Id">The ID to close at the matching end tag, if any.</param>
    private readonly record struct DefinitionFrame(SvgDefinitionStyle Style, string? Id);
}
