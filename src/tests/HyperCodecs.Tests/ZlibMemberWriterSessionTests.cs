// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Tests the compressor that writes successive zlib members into a buffer writer.</summary>
public sealed class ZlibMemberWriterSessionTests
{
    /// <summary>The bytes of the data in the tests.</summary>
    private const int Length = 300;

    /// <summary>The bytes of the first block of a member that is written in two blocks.</summary>
    private const int FirstBlock = 100;

    /// <summary>Checks that a member written in two blocks inflates to the data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_TwoBlocks_MakesOneMemberThatInflatesToTheData()
    {
        var data = CompatTestStreams.Data(Length);
        var output = new ArrayBufferWriter<byte>();
        using (var session = ZlibMemberWriterSession.Open(output))
        {
            session.Begin();
            session.Write(data.AsSpan(0, FirstBlock), final: false, CancellationToken.None);
            session.Write(data.AsSpan(FirstBlock), final: true, CancellationToken.None);
        }

        var inflated = new byte[Length];
        BoundedZlib.Decode(output.WrittenSpan, inflated, CancellationToken.None);
        await Assert.That(inflated.AsSpan().SequenceEqual(data)).IsTrue();
    }

    /// <summary>Checks that a second member starts again after the first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Begin_SecondMember_StartsAFreshStream()
    {
        var data = CompatTestStreams.Data(Length);
        var output = new ArrayBufferWriter<byte>();
        using var session = ZlibMemberWriterSession.Open(output);
        session.Begin();
        session.Write(data, final: true, CancellationToken.None);
        var firstLength = output.WrittenCount;
        session.Begin();
        session.Write(data, final: true, CancellationToken.None);
        await Assert.That(output.WrittenCount).IsEqualTo(firstLength + firstLength);
    }

    /// <summary>Checks that a writer that gives no space is reported instead of looping forever.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_WriterWithoutSpace_ThrowsInvalidOperation()
    {
        using var session = ZlibMemberWriterSession.Open(new FullWriter());
        session.Begin();
        await Assert.That(() => session.Write(CompatTestStreams.Data(Length), final: true, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>A buffer writer that never has room.</summary>
    private sealed class FullWriter : IBufferWriter<byte>
    {
        /// <inheritdoc />
        public void Advance(int count)
        {
            // Nothing is ever written.
        }

        /// <inheritdoc />
        public Memory<byte> GetMemory(int sizeHint = 0) => Memory<byte>.Empty;

        /// <inheritdoc />
        public Span<byte> GetSpan(int sizeHint = 0) => Span<byte>.Empty;
    }
}
