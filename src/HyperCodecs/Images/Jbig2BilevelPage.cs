// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>A packed PDF image and its destination in a batch of embedded JBIG2 pages.</summary>
/// <param name="Pixels">Top-down one-bit rows, byte-aligned and most-significant-bit first, with zero for black and one for white.</param>
/// <param name="Size">The visible image dimensions.</param>
/// <param name="Destination">The output for this image's embedded segments. Use a distinct writer for each page and the globals.</param>
[DebuggerDisplay("{Size}")]
public readonly record struct Jbig2BilevelPage(ReadOnlyMemory<byte> Pixels, ImageSize Size, IBufferWriter<byte> Destination);
