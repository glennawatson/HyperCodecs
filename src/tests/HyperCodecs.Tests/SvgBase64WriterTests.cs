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
}
