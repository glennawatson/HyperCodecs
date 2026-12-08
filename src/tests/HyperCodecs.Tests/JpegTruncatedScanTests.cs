// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks that scans cut off at every kind of symbol decode what they have in recovery mode.</summary>
public sealed class JpegTruncatedScanTests
{
    /// <summary>The width and height of one block.</summary>
    private const int Block = 8;

    /// <summary>The bits of an eight-bit code for symbol one.</summary>
    private const string NewCoefficient = "00000000";

    /// <summary>The bits of an eight-bit code for the end of a band.</summary>
    private const string EndOfBand = "00000001";

    /// <summary>The number of nonzero coefficients the first detail scan writes.</summary>
    private const int NonzeroCount = 9;

    /// <summary>The detail refinement approximation byte.</summary>
    private const int Refinement = 0x10;

    /// <summary>The first detail approximation byte.</summary>
    private const int FirstApproximation = 1;

    /// <summary>The last zigzag position of a block.</summary>
    private const int LastCoefficient = 63;

    /// <summary>The symbol that codes a new coefficient of magnitude one with no zero run.</summary>
    private const byte OneBit = 0x01;

    /// <summary>The DC symbol with a nine bit magnitude.</summary>
    private const byte NineBits = 9;

    /// <summary>The code length of the wide detail table.</summary>
    private const int WideCode = 8;

    /// <summary>The code length of the five-bit tables.</summary>
    private const int FiveBitCode = 5;

    /// <summary>The code length of a two-bit code.</summary>
    private const int PairCode = 2;

    /// <summary>The number of symbols in the wide detail table.</summary>
    private const byte SymbolCount = 2;

    /// <summary>The first restart marker index.</summary>
    private const int FirstRestart = 0;

    /// <summary>Recovers from a scan that ends before each kind of Huffman symbol or magnitude.</summary>
    /// <param name="scenario">The truncated layout.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the scan is recovered.</returns>
    [Test]
    [Arguments(JpegTruncatedScenario.NoEntropy)]
    [Arguments(JpegTruncatedScenario.CutAverageMagnitude)]
    [Arguments(JpegTruncatedScenario.CutDetailSymbol)]
    [Arguments(JpegTruncatedScenario.MissingRestart)]
    [Arguments(JpegTruncatedScenario.NoRefinement)]
    [Arguments(JpegTruncatedScenario.CutRefinementSign)]
    [Arguments(JpegTruncatedScenario.CutRefinedRun)]
    [Arguments(JpegTruncatedScenario.CutEndRun)]
    public async Task Decode_TruncatedScan_Recovers(JpegTruncatedScenario scenario, CancellationToken cancellationToken)
    {
        var source = Build(scenario);
        var header = JpegHeader.Read(source, sizeOnly: false, cancellationToken);
        var output = new byte[header.Size.Width * header.Size.Height];
        JpegDiscreteCosineTransform.Decode(source, output, header, [], true, cancellationToken);
        await Assert.That(output).IsNotEmpty();
    }

    /// <summary>Rejects the same truncation outside recovery mode.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the scan is rejected.</returns>
    [Test]
    public async Task Decode_TruncatedScan_WithoutRecovery_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Build(JpegTruncatedScenario.NoEntropy);
        var header = JpegHeader.Read(source, sizeOnly: false, cancellationToken);
        var output = new byte[header.Size.Width * header.Size.Height];
        await Assert.That(() => JpegDiscreteCosineTransform.Decode(source, output, header, [], false, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Recovers from an incomplete restart marker and rejects it otherwise.</summary>
    /// <param name="recover">Whether recovery is allowed.</param>
    /// <returns>A task that completes after both behaviours are checked.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Restart_MissingMarker_FollowsRecoveryMode(bool recover)
    {
        var failed = ReadRestart(recover);
        await Assert.That(failed).IsEqualTo(recover);
    }

    /// <summary>Checks the constructor that enables recovery without the unstuffed flag.</summary>
    /// <returns>A task that completes after the flag is checked.</returns>
    [Test]
    public async Task Constructor_RecoveryOnly_ReportsEndOfInput()
    {
        var failed = ReadPastEnd();
        await Assert.That(failed).IsTrue();
    }

    /// <summary>Reads past the end of an empty source with recovery enabled.</summary>
    /// <returns>Whether the reader reported physical exhaustion.</returns>
    private static bool ReadPastEnd()
    {
        var bits = new JpegEntropyBits([], true);
        _ = bits.Read(1);
        return bits.FailedAtEnd;
    }

    /// <summary>Starts a restart check at the end of the source.</summary>
    /// <param name="recover">Whether recovery is allowed.</param>
    /// <returns>Whether the reader reported physical exhaustion.</returns>
    private static bool ReadRestart(bool recover)
    {
        var bits = new JpegEntropyBits([], recover);
        try
        {
            bits.Restart(FirstRestart);
        }
        catch (InvalidDataException)
        {
            return false;
        }

        return bits.FailedAtEnd;
    }

    /// <summary>Builds a truncated stream for one scenario.</summary>
    /// <param name="scenario">The truncation.</param>
    /// <returns>The JPEG bytes with no end-of-image marker.</returns>
    private static byte[] Build(JpegTruncatedScenario scenario) => scenario switch
    {
        JpegTruncatedScenario.NoEntropy => Sequential(JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0), []),
        JpegTruncatedScenario.CutAverageMagnitude => Sequential(JpegTestStream.Huffman(JpegTestStream.FirstTable, PairCode, NineBits), [0x00]),
        JpegTruncatedScenario.CutDetailSymbol => Sequential(JpegTestStream.Huffman(JpegTestStream.FirstTable, FiveBitCode, 0), [0x00]),
        JpegTruncatedScenario.MissingRestart => Restarting(),
        _ => Progressive(scenario),
    };

    /// <summary>Builds a two-block stream that declares a restart after the first block but has no marker.</summary>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] Restarting() => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Block + Block, Block),
        JpegTestStream.RestartInterval(1),
        JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
        JpegTestStream.Entropy("00"));

    /// <summary>Builds a one-block sequential stream with a chosen average table.</summary>
    /// <param name="average">The average Huffman table.</param>
    /// <param name="entropy">The scan data.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] Sequential(byte[] average, byte[] entropy) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Block, Block),
        average,
        JpegTestStream.Huffman(JpegTestStream.DetailTable, FiveBitCode, 0),
        JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
        entropy);

    /// <summary>Builds a progressive stream whose last scan is cut.</summary>
    /// <param name="scenario">The truncation of the refinement scan.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] Progressive(JpegTruncatedScenario scenario)
    {
        var first = string.Concat(string.Concat(Enumerable.Repeat($"{NewCoefficient}1", NonzeroCount)), EndOfBand);
        var refinement = scenario switch
        {
            JpegTruncatedScenario.CutRefinementSign => JpegTestStream.Entropy(NewCoefficient),
            JpegTruncatedScenario.CutRefinedRun => JpegTestStream.Entropy($"{NewCoefficient}10000000"),
            JpegTruncatedScenario.CutEndRun => JpegTestStream.Entropy(EndOfBand),
            _ => [],
        };
        return JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame2, Block, Block),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.HuffmanCounts(JpegTestStream.DetailTable, EightBitCounts(), OneBit, 0),
            JpegTestStream.Scan(0, 0, 0, JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            JpegTestStream.Entropy("0"),
            JpegTestStream.Scan(1, LastCoefficient, FirstApproximation, JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            JpegTestStream.Entropy(first),
            JpegTestStream.Scan(1, LastCoefficient, Refinement, JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            refinement);
    }

    /// <summary>Counts two symbols with eight-bit codes.</summary>
    /// <returns>The sixteen code length counts.</returns>
    private static byte[] EightBitCounts()
    {
        var counts = new byte[JpegHuffman.CodeLengths];
        counts[WideCode - 1] = SymbolCount;
        return counts;
    }
}
