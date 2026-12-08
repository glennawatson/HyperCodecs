// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Tests;

/// <summary>A buffer writer whose spans are the bytes of an input, to test that writers refuse to overwrite their input.</summary>
/// <param name="input">The input bytes.</param>
internal sealed class OverlappingWriter(byte[] input) : IBufferWriter<byte>
{
    /// <inheritdoc/>
    public void Advance(int count)
    {
    }

    /// <inheritdoc/>
    public Memory<byte> GetMemory(int sizeHint = 0) => input;

    /// <inheritdoc/>
    public Span<byte> GetSpan(int sizeHint = 0) => input;
}
