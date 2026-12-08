// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks that the code-block scan gives the same decisions for reference-type and value-type writers.</summary>
public sealed class Jpeg2000EncodeBlockWriterTests
{
    /// <summary>The block side in coefficients.</summary>
    private const int Side = 8;

    /// <summary>The number of sign values.</summary>
    private const int Signs = 2;

    /// <summary>The padded row distance.</summary>
    private const int Stride = Side + Jpeg2000EncodeBlock.Border;

    /// <summary>The number of magnitude bits of the test coefficients.</summary>
    private const int Planes = 5;

    /// <summary>One in this many coefficients is nonzero, so that whole stripe columns stay insignificant.</summary>
    private const int Sparsity = 6;

    /// <summary>The seed of the coefficient pattern.</summary>
    private const uint Seed = 0x2468ACE1;

    /// <summary>The capacity for the recorded decisions.</summary>
    private const int Capacity = 1 << 16;

    /// <summary>Scans every pass of every plane with both writer kinds and compares their decisions.</summary>
    /// <param name="raw">Whether sign bits bypass context prediction.</param>
    /// <param name="causal">Whether the scan ignores significance from the following stripe.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task WritePass_ClassAndStructWriters_RecordTheSameDecisions(bool raw, bool causal)
    {
        var values = new short[Stride * (Side + Jpeg2000EncodeBlock.Border)];
        var state = Seed;
        for (var row = 0; row < Side; row++)
        {
            for (var column = 0; column < Side; column++)
            {
                var magnitude = Jpeg2000TestNoise.Next(ref state, Sparsity) == 0 ? (short)Jpeg2000TestNoise.Next(ref state, 1 << Planes) : (short)0;
                var negative = Jpeg2000TestNoise.Next(ref state, Signs) == 0;
                values[((row + 1) * Stride) + column + 1] = negative ? (short)(magnitude | short.MinValue) : magnitude;
            }
        }

        var viaClass = new Jpeg2000ClassSymbolWriter(raw);
        var storage = new int[Capacity];
        var viaStruct = new Jpeg2000SpanSymbolWriter(storage, raw);
        Scan(ref viaClass, values, causal);
        Scan(ref viaStruct, values, causal);

        var recorded = viaClass.Symbols.Count;
        var matches = viaStruct.Symbols.SequenceEqual(viaClass.Symbols.ToArray());

        await Assert.That(recorded).IsGreaterThan(0);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Runs the cleanup, propagation and refinement scans for each plane.</summary>
    /// <typeparam name="TWriter">The symbol writer.</typeparam>
    /// <param name="writer">The writer that records the decisions.</param>
    /// <param name="values">The padded sign-magnitude coefficients.</param>
    /// <param name="causal">Whether the scan ignores significance from the following stripe.</param>
    private static void Scan<TWriter>(ref TWriter writer, short[] values, bool causal)
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        var signs = new sbyte[values.Length];
        var flags = new byte[values.Length];
        var block = new Jpeg2000EncodeBlockWorkspace<short>(values, signs, flags, new(Side, Side), 0, causal);
        Span<byte> contexts = stackalloc byte[Jpeg2000Block.ContextCount];
        Jpeg2000Block.ResetContexts(contexts);
        var magnitude = (short)(1 << (Planes - 1));
        Jpeg2000EncodeBlock.WritePass(ref writer, block, contexts, magnitude, Jpeg2000EncodeBlock.Pass.Cleanup);
        while (magnitude > 1)
        {
            magnitude >>= 1;
            Jpeg2000EncodeBlock.WritePass(ref writer, block, contexts, magnitude, Jpeg2000EncodeBlock.Pass.Propagate);
            Jpeg2000EncodeBlock.WritePass(ref writer, block, contexts, magnitude, Jpeg2000EncodeBlock.Pass.Refine);
            Jpeg2000EncodeBlock.WritePass(ref writer, block, contexts, magnitude, Jpeg2000EncodeBlock.Pass.Cleanup);
        }
    }
}
