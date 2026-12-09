// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks that the code-block scans give the same samples for reference-type and value-type readers.</summary>
public sealed class Jpeg2000DecodeBlockReaderTests
{
    /// <summary>The block side in coefficients.</summary>
    private const int Side = 8;

    /// <summary>The padding around the block.</summary>
    private const int Border = 2;

    /// <summary>The padded row distance.</summary>
    private const int Stride = Side + Border;

    /// <summary>The padded index of the seeded coefficient.</summary>
    private const int Centre = (Stride * Half) + Half;

    /// <summary>Half of the block side.</summary>
    private const int Half = Side >> 1;

    /// <summary>The seed of the decision noise.</summary>
    private const uint Seed = 0x13579BDF;

    /// <summary>The first plane above the refined bit.</summary>
    private const short Magnitude = 1;

    /// <summary>Scans significance and refinement with both reader kinds and compares the samples.</summary>
    /// <param name="raw">Whether sign bits arrive without context prediction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ScanSignificanceAndRefinement_ClassAndStructReaders_ReconstructTheSameBlock(bool raw)
    {
        var viaClass = Scan(new(raw, Seed));
        var viaStruct = ScanWithStruct(raw);

        await Assert.That(Array.Exists(viaClass, static value => value != 0)).IsTrue();
        await Assert.That(viaStruct.AsSpan().SequenceEqual(viaClass)).IsTrue();
    }

    /// <summary>Scans a block with the value-type reader.</summary>
    /// <param name="raw">Whether sign bits arrive without context prediction.</param>
    /// <returns>The padded samples.</returns>
    private static short[] ScanWithStruct(bool raw)
    {
        var reader = new Jpeg2000SpanSymbolReader(raw, Seed);
        return Run(ref reader);
    }

    /// <summary>Scans a block with the reference-type reader.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The padded samples.</returns>
    private static short[] Scan(Jpeg2000ClassSymbolReader reader) => Run(ref reader);

    /// <summary>Seeds one significant coefficient and runs both scans.</summary>
    /// <typeparam name="TReader">The symbol source.</typeparam>
    /// <param name="reader">The reader.</param>
    /// <returns>The padded samples.</returns>
    private static short[] Run<TReader>(ref TReader reader)
        where TReader : IJpeg2000SymbolReader, allows ref struct
    {
        var samples = new short[Stride * Stride];
        var flags = new byte[samples.Length];
        samples[Centre] = Magnitude << 1;
        Jpeg2000Block.AddNeighbor(flags, Centre, Stride, false);
        flags[Centre] |= Jpeg2000Block.Refined;
        Span<byte> contexts = stackalloc byte[Jpeg2000Block.ContextCount];
        Jpeg2000Block.ResetContexts(contexts);
        var band = new Jpeg2000TileBand(0, 0, Side, Side, Jpeg2000Tile.BandKind.Low, new(1, 0), default);
        Jpeg2000Block.ScanSignificanceAndRefinement(ref reader, samples, flags, band, contexts, Magnitude);
        return samples;
    }
}
