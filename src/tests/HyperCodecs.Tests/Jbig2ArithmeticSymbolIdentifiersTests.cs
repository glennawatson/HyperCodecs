// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using HyperCodecs.Images.Jbig2;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the arithmetic symbol prefix model from T.88 Annex A.3.</summary>
public sealed class Jbig2ArithmeticSymbolIdentifiersTests
{
    /// <summary>Decodes repeated identifiers with implicit, inline, rented dense and sparse models.</summary>
    /// <param name="symbolCount">The full identifier space.</param>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>The identifier sequence assertion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(13)]
    [Arguments(1025)]
    [Arguments(70_000)]
    public async Task Read_FixedWidthIdentifiers_AdaptsAcrossDecisions(int symbolCount, CancellationToken token)
    {
        int[] expected = [symbolCount - 1, 0, symbolCount / sizeof(ushort), 0, symbolCount - 1];
        var coded = Encode(symbolCount, expected, token);
        var decoded = Decode(symbolCount, expected.Length, coded, token);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Writes known identifiers with an independent prefix-history model.</summary>
    /// <param name="symbolCount">The announced identifier space.</param>
    /// <param name="identifiers">The identifiers to code.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A terminated arithmetic segment.</returns>
    private static byte[] Encode(int symbolCount, ReadOnlySpan<int> identifiers, CancellationToken token)
    {
        const int ScratchSize = 128;
        Span<byte> scratch = stackalloc byte[ScratchSize];
        var writer = new Jpeg2000MqWriter(scratch);
        Dictionary<uint, byte> states = [];
        var width = BitOperations.RoundUpToPowerOf2((uint)symbolCount);
        foreach (var identifier in identifiers)
        {
            token.ThrowIfCancellationRequested();
            var unsigned = (uint)identifier;
            for (var mask = width >> 1; mask != 0; mask >>= 1)
            {
                var history = (width | unsigned) / (mask << 1);
                var bit = (unsigned & mask) == 0 ? 0 : 1;
                writer.Write(ref CollectionsMarshal.GetValueRefOrAddDefault(states, history, out _), bit);
            }
        }

        var payload = writer.Finish();
        var encoded = new byte[payload.Length + sizeof(ushort)];
        payload.CopyTo(encoded);
        Jbig2ArithmeticDictionaryInput.Terminator.CopyTo(encoded.AsSpan(payload.Length));
        return encoded;
    }

    /// <summary>Decodes the sequence with the library's prefix state.</summary>
    /// <param name="symbolCount">The announced identifier space.</param>
    /// <param name="length">The number of identifiers in the segment.</param>
    /// <param name="encoded">The terminated arithmetic segment.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The decoded identifiers.</returns>
    private static int[] Decode(int symbolCount, int length, ReadOnlySpan<byte> encoded, CancellationToken token)
    {
        Span<byte> scratch = stackalloc byte[ArithmeticSymbolIdentifiers.InlineCount];
        scratch.Fill(byte.MaxValue);
        using var identifiers = new ArithmeticSymbolIdentifiers(symbolCount, scratch);
        var decoder = new ArithmeticDecoder(encoded);
        var decoded = new int[length];
        for (var index = 0; index < length; index++)
        {
            token.ThrowIfCancellationRequested();
            decoded[index] = ArithmeticSymbolIdentifiers.Read(ref decoder, identifiers);
        }

        return decoded;
    }
}
