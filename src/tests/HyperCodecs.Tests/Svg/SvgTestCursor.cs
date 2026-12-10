// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Xml;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Opens a cursor on a bare SVG element, for tests of the helpers that read one element.</summary>
internal static class SvgTestCursor
{
    /// <summary>Opens a cursor positioned on the element in the markup.</summary>
    /// <param name="markup">The element markup, without an SVG root.</param>
    /// <returns>The cursor; its render store is empty unless a style keeps text.</returns>
    internal static async Task<SvgXmlCursor> Open(string markup)
    {
        var reader = XmlReader.Create(new StringReader(markup), new() { Async = true });
        _ = await reader.MoveToContentAsync();
        return new(reader, new SvgRenderReads(), CancellationToken.None);
    }
}
