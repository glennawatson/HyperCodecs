// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if !NET11_0_OR_GREATER
using System.Buffers;
using HyperCodecs.Compat;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Verifies the fallback zlib stream adapters expose only their supported operations.</summary>
public sealed class ZlibStreamContractTests
{
    /// <summary>Checks that array reads consume bytes in order and premature end is an error.</summary>
    /// <param name="png">Whether to read from a PNG chunk.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Input_ArrayRead_ConsumesBytesThenReportsTruncation(bool png)
    {
        byte[] source = [0x17, 0xB3];
        await using var input = OpenInput(source, png);
        var buffer = new byte[source.Length + 1];
        await Assert.That(ReadArray(input, buffer, 1, source.Length)).IsEqualTo(source.Length);
        await Assert.That(buffer.AsSpan(1).SequenceEqual(source)).IsTrue();
        await Assert.That(ReadArray(input, buffer, 0, 0)).IsEqualTo(0);
        await Assert.That(() => input.Read(buffer, 0, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the inflater's input can be read but cannot be written or repositioned.</summary>
    /// <param name="png">Whether to read from a PNG chunk.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Input_RejectsWritingAndSeeking(bool png)
    {
        await using var input = OpenInput(default, png);
        await Assert.That(input.CanRead && !input.CanSeek && !input.CanWrite).IsTrue();
        await RejectsPositioningAsync(input);
        await Assert.That(input.Flush).Throws<NotSupportedException>();
        await Assert.That(() => input.Write([], 0, 0)).Throws<NotSupportedException>();
    }

    /// <summary>Checks the compressor's output can write through to the buffer without taking ownership.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Output_ForwardsArrayWritesAndRejectsReading()
    {
        var destination = new ArrayBufferWriter<byte>();
        await using (var output = new BufferWriterOutputStream(destination))
        {
            await Assert.That(output.CanWrite && !output.CanSeek && !output.CanRead).IsTrue();
            await RejectsPositioningAsync(output);
            await Assert.That(() => output.Read([], 0, 0)).Throws<NotSupportedException>();
            byte[] bytes = [0x77, 0x2A];
            output.Write(bytes, 1, 1);
            output.Flush();
        }

        await Assert.That(Convert.ToHexString(destination.WrittenSpan)).IsEqualTo("2A");
    }

    /// <summary>Checks the size and position operations the two one-way streams cannot support.</summary>
    /// <param name="stream">The stream adapter.</param>
    /// <returns>A task representing the assertions.</returns>
    private static async Task RejectsPositioningAsync(Stream stream)
    {
        await Assert.That(() => stream.Length).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position = 0).Throws<NotSupportedException>();
        await Assert.That(() => stream.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
        await Assert.That(() => stream.SetLength(0)).Throws<NotSupportedException>();
    }

    /// <summary>Opens a contiguous or chunked compressed payload reader.</summary>
    /// <param name="source">The compressed bytes.</param>
    /// <param name="png">Whether the bytes form one PNG data chunk.</param>
    /// <returns>The readable adapter.</returns>
    private static Stream OpenInput(ReadOnlyMemory<byte> source, bool png) => png
        ? new PngChunkStream(source, 0, 0, new(PngChunk.ImageData, 0, source.Length), source.Length, CancellationToken.None)
        : new StrictZlibInput(source);

    /// <summary>Exercises the synchronous array overload against an in-memory adapter.</summary>
    /// <param name="stream">The adapter.</param>
    /// <param name="buffer">The output array.</param>
    /// <param name="offset">Where in the array the bytes start.</param>
    /// <param name="count">The requested bytes.</param>
    /// <returns>The bytes copied.</returns>
    private static int ReadArray(Stream stream, byte[] buffer, int offset, int count) => stream.Read(buffer, offset, count);
}
#endif
