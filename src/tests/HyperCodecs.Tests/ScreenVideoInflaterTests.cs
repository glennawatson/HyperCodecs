// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Checks the zlib expander of Screen Video blocks, with and without priming bytes.</summary>
public sealed class ScreenVideoInflaterTests
{
    /// <summary>A data length that is not a multiple of the priming chunk.</summary>
    private const int DataLength = 1000;

    /// <summary>A priming length of more than two chunks and not a whole number of them.</summary>
    private const int LongPrimerLength = 10_000;

    /// <summary>The shortest priming length a match can copy.</summary>
    private const int ShortPrimerLength = 3;

    /// <summary>The bytes cut from the end of a stream to leave it unfinished, more than a zlib trailer holds.</summary>
    private const int CutBytes = 10;

    /// <summary>Checks that data with a zlib header and no priming bytes expands to the bytes that were compressed.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Inflate_ZlibData_GivesTheOriginalBytes(CancellationToken cancellationToken)
    {
        using var inflater = new ScreenVideoInflater();
        var data = ScreenVideoPackets.Pattern(DataLength);
        var output = new byte[DataLength];
        var written = inflater.Inflate([], ScreenVideoPackets.Compress(data), output, cancellationToken);
        await Assert.That(written).IsEqualTo(DataLength);
        await Assert.That(output.SequenceEqual(data)).IsTrue();
    }

    /// <summary>Checks that the same expander serves blocks one after another.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Inflate_BlocksInTurn_EachGiveTheirOwnBytes(CancellationToken cancellationToken)
    {
        using var inflater = new ScreenVideoInflater();
        var first = ScreenVideoPackets.Pattern(DataLength);
        var second = ScreenVideoPackets.Ramp(DataLength, 1);
        var output = new byte[DataLength];
        _ = inflater.Inflate([], ScreenVideoPackets.Compress(first), output, cancellationToken);
        _ = inflater.Inflate([], ScreenVideoPackets.Compress(second), output, cancellationToken);
        await Assert.That(output.SequenceEqual(second)).IsTrue();
    }

    /// <summary>Checks that matches in the deflate data reach back into the priming bytes, whatever the number of chunks they were fed in.</summary>
    /// <param name="primerLength">The priming bytes.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ShortPrimerLength)]
    [Arguments(DataLength)]
    [Arguments(LongPrimerLength)]
    public async Task Inflate_PrimedData_CopiesFromThePrimer(int primerLength, CancellationToken cancellationToken)
    {
        using var inflater = new ScreenVideoInflater();
        var primer = ScreenVideoPackets.Pattern(primerLength);
        var copied = Math.Min(primerLength, DataLength);
        var deflate = new FixedDeflateWriter().Copy(copied, primerLength).ToArray();
        var output = new byte[copied];
        var written = inflater.Inflate(primer, deflate, output, cancellationToken);
        await Assert.That(written).IsEqualTo(copied);
        await Assert.That(output.SequenceEqual(primer.AsSpan(0, copied).ToArray())).IsTrue();
    }

    /// <summary>Checks that a cancelled token stops the expansion.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Inflate_CancelledToken_ThrowsOperationCanceled()
    {
        using var inflater = new ScreenVideoInflater();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var compressed = ScreenVideoPackets.Compress(ScreenVideoPackets.Pattern(DataLength));
        await Assert.That(() => inflater.Inflate([], compressed, new byte[DataLength], source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks the data that is not a whole deflate stream, or does not fit the output, with and without priming bytes.</summary>
    /// <param name="primed">Whether the call has priming bytes.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Inflate_DamagedData_ThrowsInvalidData(bool primed, CancellationToken cancellationToken)
    {
        using var inflater = new ScreenVideoInflater();
        var primer = primed ? ScreenVideoPackets.Pattern(DataLength) : [];
        var whole = primed ? new FixedDeflateWriter().Copy(DataLength, DataLength).ToArray() : ScreenVideoPackets.Compress(ScreenVideoPackets.Pattern(DataLength));
        var output = new byte[DataLength];
        await Assert.That(() => inflater.Inflate(primer, whole.AsSpan(0, whole.Length - CutBytes), output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => inflater.Inflate(primer, whole, output.AsSpan(0, DataLength - 1).ToArray(), cancellationToken)).Throws<InvalidDataException>();
        byte[] reserved = primed ? [0x07, 0x00] : [0x78, 0x01, 0x07, 0x00];
        await Assert.That(() => inflater.Inflate(primer, reserved, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the zlib headers that are refused when there are no priming bytes.</summary>
    /// <param name="length">The bytes of the data, taken from a valid stream.</param>
    /// <param name="first">The value that replaces the first byte, or -1 to keep it.</param>
    /// <param name="second">The value that replaces the second byte, or -1 to keep it.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, -1, -1)]
    [Arguments(1, -1, -1)]
    [Arguments(DataLength, 0x00, 0x00)]
    [Arguments(DataLength, -1, 0x00)]
    [Arguments(DataLength, 0x78, 0xBB)]
    public async Task Inflate_BadZlibHeader_ThrowsInvalidData(int length, int first, int second, CancellationToken cancellationToken)
    {
        using var inflater = new ScreenVideoInflater();
        var compressed = ScreenVideoPackets.Compress(ScreenVideoPackets.Pattern(DataLength));
        var data = compressed[..Math.Min(length, compressed.Length)];
        if (first >= 0)
        {
            data[0] = (byte)first;
        }

        if (second >= 0)
        {
            data[1] = (byte)second;
        }

        await Assert.That(() => inflater.Inflate([], data, new byte[DataLength], cancellationToken)).Throws<InvalidDataException>();
    }
}
