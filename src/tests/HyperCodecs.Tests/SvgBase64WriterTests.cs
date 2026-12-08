// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests;

/// <summary>Checks that the SVG data URL encodes over arbitrary writer boundaries.</summary>
public sealed class SvgBase64WriterTests
{
    /// <summary>Checks that adjacent raw writes are encoded as a single stream with padding only at the end.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the padded bytes match.</returns>
    [Test]
    public async Task Advance_SplitGroups_AppendsOnlyFinalPadding(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new SvgBase64Writer(output, cancellationToken);
        Write(ref writer, "A"u8);
        Write(ref writer, "BC"u8);
        Write(ref writer, "DE"u8);

        await Assert.That(output.WrittenSpan.SequenceEqual("QUJD"u8)).IsTrue();
        writer.Finish();
        await Assert.That(output.WrittenSpan.SequenceEqual("QUJDREU="u8)).IsTrue();
    }

    /// <summary>Ignores an empty advance and leaves the reservation open.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the output is checked.</returns>
    [Test]
    public async Task Advance_Zero_WritesNothing(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new SvgBase64Writer(output, cancellationToken);

        Write(ref writer, []);

        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Refuses a destination that gives less room than the encoded bytes need.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the failures are checked.</returns>
    [Test]
    public async Task Advance_ShortDestination_ThrowsInvalidOperation(CancellationToken cancellationToken) =>
        await Assert.That(() => WriteToShortWriter("ABC"u8.ToArray(), false, cancellationToken)).Throws<InvalidOperationException>();

    /// <summary>Refuses a destination that cannot hold the padded tail.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the failure is checked.</returns>
    [Test]
    public async Task Finish_ShortDestination_ThrowsInvalidOperation(CancellationToken cancellationToken) =>
        await Assert.That(() => WriteToShortWriter("A"u8.ToArray(), true, cancellationToken)).Throws<InvalidOperationException>();

    /// <summary>Writes a fragment without boxing the stateful writer.</summary>
    /// <typeparam name="TWriter">The concrete buffer writer type.</typeparam>
    /// <param name="writer">The writer being advanced.</param>
    /// <param name="bytes">The fragment to append.</param>
    private static void Write<TWriter>(ref TWriter writer, ReadOnlySpan<byte> bytes)
        where TWriter : IBufferWriter<byte>
    {
        bytes.CopyTo(writer.GetMemory(bytes.Length).Span);
        writer.Advance(bytes.Length);
    }

    /// <summary>Writes bytes into a destination that gives too little room, optionally finishing the stream.</summary>
    /// <param name="bytes">The bytes to write.</param>
    /// <param name="finish">Whether to finish the stream.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void WriteToShortWriter(byte[] bytes, bool finish, CancellationToken cancellationToken)
    {
        var writer = new SvgBase64Writer(new ShortWriter(), cancellationToken);
        Write(ref writer, bytes);
        if (finish)
        {
            writer.Finish();
        }
    }

    /// <summary>A writer that always gives three bytes, whatever size is asked for.</summary>
    private sealed class ShortWriter : IBufferWriter<byte>
    {
        /// <summary>The number of bytes that every request returns.</summary>
        internal const int Capacity = 3;

        /// <summary>The backing bytes.</summary>
        private readonly byte[] _buffer = new byte[Capacity];

        /// <inheritdoc/>
        public void Advance(int count)
        {
        }

        /// <inheritdoc/>
        public Memory<byte> GetMemory(int sizeHint = 0) => _buffer;

        /// <inheritdoc/>
        public Span<byte> GetSpan(int sizeHint = 0) => _buffer;
    }
}
