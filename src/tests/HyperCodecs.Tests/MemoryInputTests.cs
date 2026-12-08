// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Tests the helpers that open memory as a stream and find the owner of borrowed memory.</summary>
public sealed class MemoryInputTests
{
    /// <summary>The bytes of the data in the tests.</summary>
    private const int Length = 10;

    /// <summary>The bytes the first read asks for.</summary>
    private const int FirstRead = 4;

    /// <summary>Checks that memory that a memory manager owns gives that owner, and memory of an array gives none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetOwner_ManagerBackedMemory_GivesTheManager()
    {
        using var manager = new ArrayMemoryManager(new byte[Length]);
        await Assert.That(MemoryInput.GetOwner(manager.Memory)).IsSameReferenceAs(manager);
        await Assert.That(MemoryInput.GetOwner(new byte[Length])).IsNull();
    }

    /// <summary>Checks that a stream over memory gives its bytes from the start.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_Memory_ReadsItsBytes()
    {
        var data = CompatTestStreams.Data(Length);
        await using var stream = MemoryInput.Open(data);
        var read = new byte[Length];
        await stream.ReadExactlyAsync(read);
        await Assert.That(read.AsSpan().SequenceEqual(data)).IsTrue();
    }

    /// <summary>Checks that the stream that does not seek gives its bytes in order and refuses what it cannot do.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_StreamThatDoesNotSeek_GivesTheBytesInOrder()
    {
        var data = CompatTestStreams.Data(Length);
        await using var stream = new MemoryInputStream(data);
        var first = new byte[FirstRead];
        var rest = new byte[Length];
        await Assert.That(stream.Read(first, 0, first.Length)).IsEqualTo(FirstRead);
        await Assert.That(stream.Read(rest)).IsEqualTo(Length - FirstRead);
        await Assert.That(stream.Read(rest)).IsEqualTo(0);
        await Assert.That(first.AsSpan().SequenceEqual(data.AsSpan(0, FirstRead))).IsTrue();
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanSeek).IsFalse();
        await Assert.That(stream.CanWrite).IsFalse();
    }

    /// <summary>Checks that the stream that does not seek refuses to seek, to write, to flush and to report a length or position.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Members_StreamThatDoesNotSeek_RefuseWhatTheyCannotDo()
    {
        await using var stream = new MemoryInputStream(new byte[Length]);
        await Assert.That(() => stream.Length).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position = 0).Throws<NotSupportedException>();
        await Assert.That(() => stream.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
        await Assert.That(() => stream.SetLength(0)).Throws<NotSupportedException>();
        await Assert.That(() => stream.Write(new byte[1], 0, 1)).Throws<NotSupportedException>();
        await Assert.That(() => stream.Flush()).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a closed stream cannot be read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ClosedStream_ThrowsObjectDisposed()
    {
        var stream = new MemoryInputStream(new byte[Length]);
        await stream.DisposeAsync();
        await Assert.That(stream.CanRead).IsFalse();
        await Assert.That(() => stream.Read(new byte[1])).Throws<ObjectDisposedException>();
    }

    /// <summary>A memory manager over an array.</summary>
    /// <param name="bytes">The bytes.</param>
    private sealed class ArrayMemoryManager(byte[] bytes) : MemoryManager<byte>
    {
        /// <inheritdoc />
        public override Span<byte> GetSpan() => bytes;

        /// <inheritdoc />
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Unpin()
        {
            // Nothing is pinned.
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            // The array is owned by the test.
        }
    }
}
