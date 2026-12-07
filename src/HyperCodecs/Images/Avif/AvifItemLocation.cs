// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp4;

namespace HyperCodecs.Images.Avif;

/// <summary>The source and extent table of one AVIF item.</summary>
/// <param name="Data">The bytes to which offsets are relative.</param>
/// <param name="Extents">The extent descriptors' byte range in the file.</param>
/// <param name="ExtentCount">The number of extent descriptors.</param>
/// <param name="Widths">The width of each variable-size field.</param>
/// <param name="BaseOffset">The common offset added to every extent offset.</param>
internal readonly record struct AvifItemLocation(Mp4Box Data, Range Extents, int ExtentCount, AvifLocationWidths Widths, ulong BaseOffset);
