// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the primary T.814 block passes with complete standard-native codewords.</summary>
public class Jpeg2000HighThroughputBenchmarks
{
    /// <summary>The code-block dimensions in samples.</summary>
    private const int Side = 64;

    /// <summary>The number of samples in the reuseable coefficient plane.</summary>
    private const int Area = Side * Side;

    /// <summary>The number of coefficients in the current quad row.</summary>
    private const int QuadSide = Side / 2;

    /// <summary>The number of initial variable length code bits in the final partial byte.</summary>
    private const int Partial = 4;

    /// <summary>The sign stream byte width and shift between full reverse variable length code bytes.</summary>
    private const int ByteBits = Jpeg2000SamplePrecision.ByteBits;

    /// <summary>The reusable writable coefficient plane.</summary>
    private readonly int[] _samples = new int[Area];

    /// <summary>The reusable refinement segment with alternating set bits.</summary>
    private readonly byte[] _refinement = new byte[Area / ByteBits];

    /// <summary>The cleanup segment containing only unit magnitudes with alternating signs.</summary>
    private byte[] _cleanup = [];

    /// <summary>Builds and verifies one Annex C code for each quad context used by a dense 64-by-64 block.</summary>
    /// <exception cref="InvalidDataException">The generated benchmark codeword does not restore the expected magnitudes.</exception>
    [GlobalSetup]
    public void Setup()
    {
        const byte Alternating = 0xAA;
        _cleanup = CreateCleanup();
        _refinement.AsSpan().Fill(Alternating);
        _ = DecodeCleanup();
        foreach (var sample in _samples)
        {
            if (Math.Abs(sample) != 1)
            {
                throw new InvalidDataException("The HT benchmark input did not decode to unit magnitudes.");
            }
        }
    }

    /// <summary>Decodes signs and magnitudes straight into a full code-block.</summary>
    /// <returns>One resulting signed coefficient.</returns>
    [Benchmark]
    public int DecodeCleanup()
    {
        Jpeg2000HighThroughputCleanup.Decode(_cleanup, new Jpeg2000HighThroughputRectangle<int>(_samples, Side, Side, Side), 1, CancellationToken.None);
        return _samples[^1];
    }

    /// <summary>Decodes one refinement bit for every previously significant sample.</summary>
    /// <returns>One tagged sample.</returns>
    [Benchmark]
    public int DecodeDenseMagnitudeRefinement()
    {
        _samples.AsSpan().Fill(1 << Jpeg2000HighThroughputRefinement.TagBits);
        Jpeg2000HighThroughputRefinement.Decode(new Jpeg2000HighThroughputRectangle<int>(_samples, Side, Side, Side), _refinement, false, true, CancellationToken.None);
        return _samples[^1];
    }

    /// <summary>Discovers eligible neighbours and interleaves new significance with signs.</summary>
    /// <returns>One tagged sample.</returns>
    [Benchmark]
    public int DecodeSparseSignificancePropagation()
    {
        const int SeedInterval = 32;
        _samples.AsSpan().Clear();
        for (var index = 0; index < _samples.Length; index += SeedInterval)
        {
            _samples[index] = 1 << Jpeg2000HighThroughputRefinement.TagBits;
        }

        Jpeg2000HighThroughputRefinement.Decode(new Jpeg2000HighThroughputRectangle<int>(_samples, Side, Side, Side), _refinement, true, false, CancellationToken.None);
        return _samples[1];
    }

    /// <summary>Places the first adaptive run length one-symbol and consecutive dense variable length code codes into a standalone cleanup segment.</summary>
    /// <returns>A complete T.814 cleanup codeword segment.</returns>
    private static byte[] CreateCleanup()
    {
        const int TopCodeLength = 7;
        const int LaterFirstCodeLength = 5;
        const int LaterCodeLength = 3;
        const int PrefixBytes = Area / ByteBits;
        const int AdaptiveRunLengthBytes = 1;
        const int SuffixTrailer = sizeof(ushort);
        const int VariableLengthCodeBits = (QuadSide * TopCodeLength) + ((QuadSide - 1) * (LaterFirstCodeLength + ((QuadSide - 1) * LaterCodeLength)));
        const int Suffix = AdaptiveRunLengthBytes + SuffixTrailer + ((VariableLengthCodeBits - Partial + ByteBits - 1) / ByteBits);
        const byte Signs = 0xAA;
        const int LowNibble = 0xF;
        var bytes = new byte[PrefixBytes + Suffix];
        bytes.AsSpan(0, PrefixBytes).Fill(Signs);
        bytes[^1] = (byte)(Suffix >> Partial);
        bytes[^SuffixTrailer] = (byte)(Suffix & LowNibble);
        var position = 0;
        for (var y = 0; y < QuadSide; y++)
        {
            var length = y == 0 ? TopCodeLength : LaterFirstCodeLength;
            WriteCode(bytes, ref position, y == 0 ? 0x5B : 0x1A, length);
            for (var x = 1; x < QuadSide; x++)
            {
                WriteCode(bytes, ref position, y == 0 ? 0x15 : 0, y == 0 ? TopCodeLength : LaterCodeLength);
            }
        }

        return bytes;
    }

    /// <summary>Writes an Annex C codeword into the reverse variable length code stream.</summary>
    /// <param name="bytes">The cleanup segment under construction.</param>
    /// <param name="position">The number of variable length code bits previously written.</param>
    /// <param name="code">The little-endian codeword.</param>
    /// <param name="length">The number of bits used by this code.</param>
    private static void WriteCode(Span<byte> bytes, ref int position, int code, int length)
    {
        const int Trailer = sizeof(ushort);
        for (var bit = 0; bit < length; bit++)
        {
            var value = (code >> bit) & 1;
            if (position < Partial)
            {
                bytes[^Trailer] |= (byte)(value << (position + Partial));
            }
            else
            {
                var remaining = position - Partial;
                bytes[^(Trailer + 1 + (remaining / ByteBits))] |= (byte)(value << (remaining % ByteBits));
            }

            position++;
        }
    }
}
