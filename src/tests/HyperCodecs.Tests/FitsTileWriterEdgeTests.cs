// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks tiled FITS writing with unusual shapes, sample types and quantization inputs.</summary>
public sealed class FitsTileWriterEdgeTests
{
    /// <summary>The width that forces the smallest HCOMPRESS tile height.</summary>
    private const int WideTile = 8192;

    /// <summary>The height that leaves a short last tile.</summary>
    private const int UnevenHeight = 9;

    /// <summary>The quantization step.</summary>
    private const double Step = 0.5;

    /// <summary>The number of samples in the quantized rows.</summary>
    private const int RowSamples = 8;

    /// <summary>The value too large for the quantized grid.</summary>
    private const float Huge = 1e30F;

    /// <summary>The dimensions of the quantized rows.</summary>
    private static readonly int[] RowAxes = [RowSamples];

    /// <summary>Widens the last HCOMPRESS tile so that no tile is smaller than the minimum.</summary>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeTiledSamples_HCompressUnevenHeight_WidensLastTile(CancellationToken cancellationToken)
    {
        var samples = new short[WideTile * UnevenHeight];
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(samples, [WideTile, UnevenHeight], FitsScaling.Identity, FitsTileCompression.HCompress, file, cancellationToken);
        var decoded = new short[samples.Length];
        _ = FitsImages.ReadRaw(file.WrittenSpan, decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Rejects codecs that cannot carry the sample type.</summary>
    /// <param name="compression">The codec.</param>
    /// <param name="useDouble">Whether the samples are doubles instead of floats.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FitsTileCompression.Rice, false)]
    [Arguments(FitsTileCompression.Plio, false)]
    [Arguments(FitsTileCompression.Plio, true)]
    [Arguments(FitsTileCompression.HCompress, false)]
    public async Task EncodeTiledSamples_FloatingPointWithIntegerCodec_Throws(FitsTileCompression compression, bool useDouble, CancellationToken cancellationToken)
    {
        var file = new ArrayBufferWriter<byte>();
        if (useDouble)
        {
            await Assert.That(() => FitsImages.EncodeTiledSamples(new double[RowSamples], RowAxes, FitsScaling.Identity, compression, file, cancellationToken)).Throws<ArgumentException>();
        }
        else
        {
            await Assert.That(() => FitsImages.EncodeTiledSamples(new float[RowSamples], RowAxes, FitsScaling.Identity, compression, file, cancellationToken)).Throws<ArgumentException>();
        }
    }

    /// <summary>Rejects quantization of integers and quantization with PLIO.</summary>
    /// <param name="compression">The codec.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FitsTileCompression.Rice)]
    [Arguments(FitsTileCompression.Plio)]
    public async Task EncodeQuantizedSamples_UnsupportedCombination_Throws(FitsTileCompression compression, CancellationToken cancellationToken)
    {
        var file = new ArrayBufferWriter<byte>();
        FitsQuantizedEncodingOptions options = new(Step, 0, false);
        await Assert.That(() => FitsImages.EncodeQuantizedSamples(new int[RowSamples], RowAxes, FitsScaling.Identity, compression, options, file, cancellationToken)).Throws<ArgumentException>();
        var floats = new float[RowSamples];
        await Assert.That(() => FitsImages.EncodeQuantizedSamples(floats, RowAxes, FitsScaling.Identity, FitsTileCompression.Plio, options, file, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Stores tiles that cannot be quantized as lossless fallbacks.</summary>
    /// <param name="kind">Which unrepresentable value the tile holds.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(0x02)]
    [Arguments(0x03)]
    public async Task EncodeQuantizedSamples_UnrepresentableTile_FallsBackToLossless(int kind, CancellationToken cancellationToken)
    {
        float[] samples =
        [
            kind == 0 ? float.PositiveInfinity : 0F,
            kind == 1 ? float.NegativeInfinity : 1F,
            kind == 0x02 ? Huge : 0F,
            kind == 0x03 ? -Huge : 1F,
            0F,
            0F,
            0F,
            0F,
        ];
        var file = new ArrayBufferWriter<byte>();
        FitsQuantizedEncodingOptions options = new(Step, 0, false);
        FitsImages.EncodeQuantizedSamples(samples, RowAxes, FitsScaling.Identity, FitsTileCompression.Rice, options, file, cancellationToken);
        var decoded = new float[RowSamples];
        _ = FitsImages.ReadRaw(file.WrittenSpan, decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(samples)).IsTrue();
    }
}
