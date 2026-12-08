// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Supplies one bilevel page and its sampling density for TIFF-FX writing.</summary>
/// <param name="Pixels">Packed top-down rows, with the most significant bit first and one for black. Each row starts on a byte boundary.</param>
/// <param name="Size">The size in pixels. The width and resolution must form an RFC 3949 combination for the chosen profile.</param>
/// <param name="HorizontalDotsPerInch">The horizontal sampling density in pixels per inch.</param>
/// <param name="VerticalDotsPerInch">The vertical sampling density in pixels per inch.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height} ({HorizontalDotsPerInch} x {VerticalDotsPerInch} dots per inch)")]
public readonly record struct TiffFaxPageSource(ReadOnlyMemory<byte> Pixels, ImageSize Size, uint HorizontalDotsPerInch, uint VerticalDotsPerInch);
