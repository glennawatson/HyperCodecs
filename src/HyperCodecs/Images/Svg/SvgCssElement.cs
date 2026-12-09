// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>Retains the selector attributes of one open XML element.</summary>
/// <param name="Name">The case-sensitive SVG type name.</param>
/// <param name="Identifier">The element identifier or null.</param>
/// <param name="Classes">The space-separated class attribute or null.</param>
/// <param name="IsDocumentRoot">Whether the element is the original document root.</param>
internal readonly record struct SvgCssElement(string Name, string? Identifier, string? Classes, bool IsDocumentRoot);
