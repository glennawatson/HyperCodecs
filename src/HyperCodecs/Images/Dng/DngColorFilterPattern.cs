// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dng;

/// <summary>The color filter's repeating plane index map and the colors of those planes.</summary>
/// <param name="Size">The repeat dimensions in stored image order.</param>
/// <param name="Indices">The indices stored in the repeating filter pattern.</param>
/// <param name="PlaneColors">The TIFF-EP color codes associated with those indices.</param>
internal readonly record struct DngColorFilterPattern(ImageSize Size, ReadOnlyMemory<byte> Indices, ReadOnlyMemory<byte> PlaneColors);
