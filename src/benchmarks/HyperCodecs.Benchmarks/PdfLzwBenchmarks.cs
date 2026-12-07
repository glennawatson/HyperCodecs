// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Compression;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the PDF LZW filter on high-entropy bytes and recurring multibyte strings.</summary>
public class PdfLzwBenchmarks
{
    /// <summary>The uncompressed length of each workload.</summary>
    private const int Bytes = 65_536;

    /// <summary>The modulus used to generate recurring strings without an all-zero shortcut.</summary>
    private const int PatternLength = 193;

    /// <summary>The raw data with repeated strings woven into the stream.</summary>
    private readonly byte[] _recurring = new byte[Bytes];

    /// <summary>The raw high-entropy data that fills and clears dictionaries.</summary>
    private readonly byte[] _entropy = new byte[Bytes];

    /// <summary>The common caller-owned encoding or decoding output.</summary>
    private readonly byte[] _destination = new byte[PdfLzw.GetMaximumEncodedLength(Bytes)];

    /// <summary>The reusable buffer writer for streaming LZW codes.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new(PdfLzw.GetMaximumEncodedLength(Bytes));

    /// <summary>The reusable buffer for recovery decoding when the output size is not part of the API.</summary>
    private readonly ReadableBuffer _recoveryOutput = new();

    /// <summary>The compressed recurring input.</summary>
    private byte[] _encodedRecurring = [];

    /// <summary>The compressed high-entropy input.</summary>
    private byte[] _encodedEntropy = [];

    /// <summary>Prepares the uncompressed and compressed inputs outside the measured loops.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 5782;
        new SeededRandom(Seed).NextBytes(_entropy);
        for (var i = 0; i < _recurring.Length; i++)
        {
            _recurring[i] = (byte)(i % PatternLength);
        }

        _encodedRecurring = Compress(_recurring);
        _encodedEntropy = Compress(_entropy);
    }

    /// <summary>Encodes recurring multibyte strings.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeRecurring() => PdfLzw.Encode(_recurring, _destination, LzwCode.EarlyChange, CancellationToken.None);

    /// <summary>Encodes high-entropy bytes across dictionary resets.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeEntropy() => PdfLzw.Encode(_entropy, _destination, LzwCode.EarlyChange, CancellationToken.None);

    /// <summary>Writes recurring data to bounded reservations in the output.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeRecurringToWriter() => EncodeToWriter(_recurring);

    /// <summary>Writes high-entropy data to bounded reservations in the output.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeEntropyToWriter() => EncodeToWriter(_entropy);

    /// <summary>Expands recurring multibyte dictionary strings.</summary>
    /// <returns>The decoded length.</returns>
    [Benchmark]
    public int DecodeRecurring() => PdfLzw.Decode(_encodedRecurring, _destination.AsSpan(0, Bytes), LzwCode.EarlyChange, CancellationToken.None);

    /// <summary>Expands high-entropy data with mostly literal codes.</summary>
    /// <returns>The decoded length.</returns>
    [Benchmark]
    public int DecodeEntropy() => PdfLzw.Decode(_encodedEntropy, _destination.AsSpan(0, Bytes), LzwCode.EarlyChange, CancellationToken.None);

    /// <summary>Expands recurring multibyte strings into a growable output.</summary>
    /// <returns>The decoded length.</returns>
    [Benchmark]
    public int DecodeRecurringToBuffer() => DecodeAvailable(_encodedRecurring);

    /// <summary>Expands mostly literal codes into a growable output.</summary>
    /// <returns>The decoded length.</returns>
    [Benchmark]
    public int DecodeEntropyToBuffer() => DecodeAvailable(_encodedEntropy);

    /// <summary>Compresses the input and saves only the used prefix for the decoder benchmark.</summary>
    /// <param name="source">The uncompressed bytes.</param>
    /// <returns>The exact encoded bytes.</returns>
    private byte[] Compress(byte[] source)
    {
        var count = PdfLzw.Encode(source, _destination, LzwCode.EarlyChange, CancellationToken.None);
        return _destination.AsSpan(0, count).ToArray();
    }

    /// <summary>Writes one complete LZW stream into the reused writer.</summary>
    /// <param name="source">The uncompressed bytes.</param>
    /// <returns>The encoded length.</returns>
    private int EncodeToWriter(ReadOnlySpan<byte> source)
    {
        var writer = _writer;
        writer.ResetWrittenCount();
        PdfLzw.EncodeTo(source, ref writer, LzwCode.EarlyChange, CancellationToken.None);
        return writer.WrittenCount;
    }

    /// <summary>Expands a stream without knowing the final output length.</summary>
    /// <param name="source">The compressed input.</param>
    /// <returns>The decoded length.</returns>
    private int DecodeAvailable(ReadOnlySpan<byte> source)
    {
        var output = _recoveryOutput;
        output.Reset();
        _ = PdfLzw.DecodeAvailable(source, ref output, LzwCode.EarlyChange, CancellationToken.None);
        return output.WrittenSpan.Length;
    }

    /// <summary>A reusable growable output that exposes its committed bytes.</summary>
    private sealed class ReadableBuffer : ILzwDecodeBuffer
    {
        /// <summary>The backing writer.</summary>
        private readonly ArrayBufferWriter<byte> _writer = new(Bytes);

        /// <inheritdoc/>
        public ReadOnlySpan<byte> WrittenSpan => _writer.WrittenSpan;

        /// <inheritdoc/>
        public void Advance(int count) => _writer.Advance(count);

        /// <inheritdoc/>
        public Memory<byte> GetMemory(int sizeHint) => _writer.GetMemory(sizeHint);

        /// <inheritdoc/>
        public Span<byte> GetSpan(int sizeHint) => _writer.GetSpan(sizeHint);

        /// <summary>Reuses the storage for the next decode.</summary>
        internal void Reset() => _writer.ResetWrittenCount();
    }
}
