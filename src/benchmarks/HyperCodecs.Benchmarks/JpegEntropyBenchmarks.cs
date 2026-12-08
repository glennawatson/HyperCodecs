// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures baseline entropy coding with different numbers of nonzero detail coefficients.</summary>
public class JpegEntropyBenchmarks
{
    /// <summary>The number of quantised blocks in a benchmark invocation.</summary>
    private const int Blocks = 128;

    /// <summary>The number of coefficients in each discrete cosine transform block.</summary>
    private const int BlockSize = JpegDiscreteCosineTransformOrder.Coefficients;

    /// <summary>The number of detail coefficients in a block.</summary>
    private const int DetailCount = BlockSize - 1;

    /// <summary>The number of nonzero detail coefficients in mostly smooth blocks.</summary>
    private const int Sparse = 7;

    /// <summary>The number of nonzero detail coefficients in detailed blocks.</summary>
    private const int Detailed = 25;

    /// <summary>The number of nonzero detail coefficients in noisy blocks.</summary>
    private const int Dense = 51;

    /// <summary>A walk step that visits each detail position because it is coprime with 63.</summary>
    private const int Step = 11;

    /// <summary>Limits the magnitude of the sample detail coefficients.</summary>
    private const int Variation = 15;

    /// <summary>The scratch size used to batch bytes before writing them.</summary>
    private const int ScratchBytes = 512;

    /// <summary>Output storage kept between benchmark invocations.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The generated coefficients in natural order.</summary>
    private readonly int[] _coefficients = new int[Blocks * BlockSize];

    /// <summary>Gets or sets the number of nonzero detail positions in every block.</summary>
    [Params(0, Sparse, Detailed, Dense)]
    public int Nonzero { get; set; }

    /// <summary>Builds blocks whose nonzero positions vary by block.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var block = 0; block < Blocks; block++)
        {
            var offset = block * BlockSize;
            _coefficients[offset] = block;
            for (var index = 0; index < Nonzero; index++)
            {
                var position = ((block + (index * Step)) % DetailCount) + 1;
                var magnitude = (index % Variation) + 1;
                _coefficients[offset + JpegDiscreteCosineTransformOrder.Zigzag[position]] = (position & 1) == 0 ? magnitude : -magnitude;
            }
        }
    }

    /// <summary>Writes a complete scan of quantised blocks using the luminance tables.</summary>
    /// <returns>The number of written, byte-stuffed bytes.</returns>
    [Benchmark]
    public int WriteEntropy()
    {
        Span<byte> scratch = stackalloc byte[ScratchBytes];
        _output.ResetWrittenCount();
        var writer = new JpegHuffmanBitSink<IBufferWriter<byte>>(new(_output, scratch), JpegEncoderTables.HuffmanCodes);
        var predictor = 0;
        for (var offset = 0; offset < _coefficients.Length; offset += BlockSize)
        {
            JpegEncoderBlock.Write(ref writer, _coefficients.AsSpan(offset, BlockSize), 0, ref predictor);
        }

        writer.Finish();
        return _output.WrittenCount;
    }
}
