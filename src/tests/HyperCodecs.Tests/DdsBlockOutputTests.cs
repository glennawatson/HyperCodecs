// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Dds;

namespace HyperCodecs.Tests;

/// <summary>Checks the fixed block output used by the DDS block writer.</summary>
public sealed class DdsBlockOutputTests
{
    /// <summary>The size of the memory behind the output.</summary>
    private const int Length = 8;

    /// <summary>Returns the remaining memory of the output through the buffer writer interface.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetMemory_WithinTheBlock_ReturnsTheRemainingMemory()
    {
        var length = MemoryLength(new byte[Length], Length);
        await Assert.That(length).IsEqualTo(Length);
    }

    /// <summary>Rejects a request larger than the block.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetMemory_PastTheBlock_Throws() =>
        await Assert.That(static () => MemoryLength(new byte[Length], Length + 1)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Gets the length of the memory returned for a size hint.</summary>
    /// <param name="destination">The block memory.</param>
    /// <param name="sizeHint">The requested size.</param>
    /// <returns>The memory length.</returns>
    private static int MemoryLength(byte[] destination, int sizeHint) => Call<DdsBlockWriter.FixedBlockOutput>(new(destination), sizeHint);

    /// <summary>Calls the interface member of a ref struct writer.</summary>
    /// <typeparam name="T">The writer type.</typeparam>
    /// <param name="writer">The writer.</param>
    /// <param name="sizeHint">The requested size.</param>
    /// <returns>The returned memory length.</returns>
    private static int Call<T>(T writer, int sizeHint)
        where T : IBufferWriter<byte>, allows ref struct => writer.GetMemory(sizeHint).Length;
}
