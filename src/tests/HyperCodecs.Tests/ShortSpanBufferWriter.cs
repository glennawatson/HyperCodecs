// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Tests;

/// <summary>A buffer writer that hands out spans of a fixed small size whatever size is asked for.</summary>
/// <param name="size">The length of every span.</param>
internal sealed class ShortSpanBufferWriter(int size) : IBufferWriter<byte>
{
    /// <summary>The backing bytes.</summary>
    private readonly byte[] _bytes = new byte[size];

    /// <inheritdoc/>
    public void Advance(int count)
    {
    }

    /// <inheritdoc/>
    public Memory<byte> GetMemory(int sizeHint = 0) => _bytes;

    /// <inheritdoc/>
    public Span<byte> GetSpan(int sizeHint = 0) => _bytes;
}
