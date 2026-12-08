// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;

namespace HyperCodecs.Tests;

/// <summary>Tests how the 64 bit sizes of an RF64 file are read from the size chunk that follows the form type.</summary>
public sealed class WaveExtendedSizesTests
{
    /// <summary>The bytes of the size chunk header and the fixed part of its body.</summary>
    private const int ChunkBytes = 8 + 28;

    /// <summary>Half the bytes of the size chunk.</summary>
    private const int HalfChunk = ChunkBytes >> 1;

    /// <summary>Checks that a stream that ends inside the size chunk gives no sizes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_StreamEndsInsideTheSizeChunk_ReturnsFalse()
    {
        await using var stream = new MemoryStream([.. "WAVE"u8, .. "ds64"u8, .. new byte[HalfChunk]]);
        stream.Position = sizeof(uint);
        await Assert.That(WaveExtendedSizes.TryRead(stream, uint.MaxValue, out _)).IsFalse();
    }

    /// <summary>Checks that a chunk that is not the size chunk gives no sizes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_ChunkWithAnotherName_ReturnsFalse()
    {
        await using var stream = new MemoryStream([.. "WAVE"u8, .. "junk"u8, .. new byte[ChunkBytes]]);
        stream.Position = sizeof(uint);
        await Assert.That(WaveExtendedSizes.TryRead(stream, uint.MaxValue, out _)).IsFalse();
    }
}
