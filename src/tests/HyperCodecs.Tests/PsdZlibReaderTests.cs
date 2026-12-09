// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Tests the reader that inflates a Photoshop zlib stream one scanline at a time.</summary>
public sealed class PsdZlibReaderTests
{
    /// <summary>The bytes of the data in the tests.</summary>
    private const int Length = 64;

    /// <summary>The scanlines in the stream.</summary>
    private const int Lines = Length / Line;

    /// <summary>The bytes of the stream that are kept to cut it short.</summary>
    private const int CutLength = 8;

    /// <summary>The bytes of a scanline.</summary>
    private const int Line = 16;

    /// <summary>Checks that every scanline is read and the stream then finishes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EveryScanline_GivesTheDataAndFinishes() => await Assert.That(ReadLines(Lines, finish: true)).IsTrue();

    /// <summary>Checks that finishing before the data is used up is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Finish_DataLeftOver_ThrowsInvalidData() => await Assert.That(static () => ReadLines(Lines - 1, finish: true)).Throws<InvalidDataException>();

    /// <summary>Checks that asking for more scanlines than the stream holds is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MoreScanlinesThanTheStreamHolds_ThrowsInvalidData() => await Assert.That(static () => ReadLines(Lines + 1, finish: false)).Throws<InvalidDataException>();

    /// <summary>Checks that a stream that is cut short is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TruncatedStream_ThrowsInvalidData()
    {
        var cut = CompatTestStreams.Zlib(CompatTestStreams.Data(Length))[..CutLength];
        await Assert.That(() => Read(cut, Lines, finish: true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a cancelled token stops the reading.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CancelledToken_ThrowsOperationCanceled()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => ReadWithToken(source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Reads scanlines of a stream of the test data.</summary>
    /// <param name="lines">How many scanlines to read.</param>
    /// <param name="finish">Whether to finish the stream.</param>
    /// <returns>Whether the scanlines held the data.</returns>
    private static bool ReadLines(int lines, bool finish) => Read(CompatTestStreams.Zlib(CompatTestStreams.Data(Length)), lines, finish);

    /// <summary>Reads scanlines of a zlib stream, checking them against the test data.</summary>
    /// <param name="stream">The zlib stream.</param>
    /// <param name="lines">How many scanlines to read.</param>
    /// <param name="finish">Whether to finish the stream.</param>
    /// <returns>Whether the scanlines held the data.</returns>
    private static bool Read(byte[] stream, int lines, bool finish)
    {
        var data = CompatTestStreams.Data(Length);
        var reader = new PsdZlibReader(stream);
        try
        {
            var line = new byte[Line];
            for (var index = 0; index < lines; index++)
            {
                reader.Read(line, CancellationToken.None);
                if (index * Line < data.Length && !line.AsSpan().SequenceEqual(data.AsSpan(index * Line, Line)))
                {
                    return false;
                }
            }

            if (finish)
            {
                reader.Finish(CancellationToken.None);
            }

            return true;
        }
        finally
        {
            reader.Dispose();
        }
    }

    /// <summary>Reads one scanline with a token.</summary>
    /// <param name="token">The token.</param>
    private static void ReadWithToken(CancellationToken token)
    {
        var reader = new PsdZlibReader(CompatTestStreams.Zlib(CompatTestStreams.Data(Length)));
        try
        {
            reader.Read(new byte[Line], token);
        }
        finally
        {
            reader.Dispose();
        }
    }
}
