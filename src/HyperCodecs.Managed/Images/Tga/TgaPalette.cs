// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tga;

/// <summary>The packed colour map bounds in a Truevision image.</summary>
/// <param name="Offset">The byte offset after the image identifier.</param>
/// <param name="FirstIndex">The first index represented in the file.</param>
/// <param name="Count">The number of stored colour map entries.</param>
/// <param name="Depth">The significant bits per entry.</param>
internal readonly record struct TgaPalette(int Offset, int FirstIndex, int Count, int Depth)
{
    /// <summary>Gets the length of a stored colour map entry.</summary>
    internal int EntryBytes => TgaHeader.BytesForDepth(Depth);

    /// <summary>Gets the length of the packed colour map.</summary>
    internal int ByteCount => Count * EntryBytes;

    /// <summary>Gets whether the palette fits the format's index space and sample layouts.</summary>
    internal bool IsSupported => Count == 0 || (FirstIndex + Count <= ushort.MaxValue + 1 && TgaHeader.IsColorDepth(Depth));
}
