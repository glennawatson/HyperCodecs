// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The current uncommitted image-data payload.</summary>
/// <param name="Capacity">The payload limit of one chunk.</param>
/// <param name="Chunk">The reserved chunk memory including framing.</param>
/// <param name="Length">The number of payload bytes in the current chunk.</param>
/// <param name="NextSequence">The next fdAT sequence number, or <see cref="DefaultImage"/> for IDAT.</param>
internal readonly record struct PngIdatBuffer(int Capacity, Memory<byte> Chunk, int Length, uint NextSequence)
{
    /// <summary>Indicates that the compressed data belongs to the default image.</summary>
    internal const uint DefaultImage = uint.MaxValue;

    /// <summary>Gets the number of sequence bytes before the compressed data.</summary>
    internal int PrefixLength => NextSequence == DefaultImage ? 0 : sizeof(uint);
}
