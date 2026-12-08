// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Reads intra quantizer weights and scale indices from an MPEG sequence or picture.</summary>
internal static class MpegVideoQuantization
{
    /// <summary>The combined size of the luma and chroma matrices for intra and inter blocks.</summary>
    internal const int MatrixBytes = MatrixPairBytes + MatrixPairBytes;

    /// <summary>The number of coefficients in the luma and chroma matrices for one mode.</summary>
    private const int MatrixPairBytes = JpegDiscreteCosineTransformOrder.Coefficients + JpegDiscreteCosineTransformOrder.Coefficients;

    /// <summary>The H.262 default weight for an inter coefficient.</summary>
    private const byte DefaultInterWeight = 16;

    /// <summary>The bits in one scale code (H.262 6.2.4).</summary>
    private const int ScaleBits = 5;

    /// <summary>The bits in one transmitted matrix weight.</summary>
    private const int WeightBits = 8;

    /// <summary>The linear MPEG-2 scale factor.</summary>
    private const int LinearScale = 2;

    /// <summary>Gets the default intra matrix (H.262 7.4.2.2).</summary>
    internal static ReadOnlySpan<byte> DefaultMatrix =>
    [
        0x08, 0x10, 0x13, 0x16, 0x1A, 0x1B, 0x1D, 0x22,
        0x10, 0x10, 0x16, 0x18, 0x1B, 0x1D, 0x22, 0x25,
        0x13, 0x16, 0x1A, 0x1B, 0x1D, 0x22, 0x22, 0x26,
        0x16, 0x16, 0x1A, 0x1B, 0x1D, 0x22, 0x25, 0x28,
        0x16, 0x1A, 0x1B, 0x1D, 0x20, 0x23, 0x28, 0x30,
        0x1A, 0x1B, 0x1D, 0x20, 0x23, 0x28, 0x30, 0x3A,
        0x1A, 0x1B, 0x1D, 0x22, 0x26, 0x2E, 0x38, 0x45,
        0x1B, 0x1D, 0x23, 0x26, 0x2E, 0x38, 0x45, 0x53,
    ];

    /// <summary>Gets the nonlinear scale by code (H.262 Table 7-6).</summary>
    private static ReadOnlySpan<byte> NonlinearScale =>
    [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x0A, 0x0C, 0x0E, 0x10, 0x12, 0x14, 0x16,
     0x18, 0x1C, 0x20, 0x24, 0x28, 0x2C, 0x30, 0x34, 0x38, 0x40, 0x48, 0x50, 0x58, 0x60, 0x68, 0x70];

    /// <summary>Reads the quantizer index and maps it to its decoding scale.</summary>
    /// <param name="bits">The slice or macroblock bitstream.</param>
    /// <param name="mpeg2">Whether H.262 scale rules apply.</param>
    /// <param name="nonlinear">Whether the picture extension selects nonlinear scaling.</param>
    /// <returns>The effective scale.</returns>
    /// <exception cref="InvalidDataException">The scale code is zero or absent.</exception>
    internal static int ReadScale(scoped ref MostSignificantBitReader bits, bool mpeg2, bool nonlinear)
    {
        var code = (int)bits.Read(ScaleBits);
        if (code == 0 || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid MPEG quantizer scale code.");
        }

        if (!mpeg2)
        {
            return code;
        }

        return nonlinear ? NonlinearScale[code] : code * LinearScale;
    }

    /// <summary>Reads the two optional quantizer matrices in a new sequence header.</summary>
    /// <param name="bits">The sequence header bitstream at load_intra_quantiser_matrix.</param>
    /// <param name="matrices">The writable luma and chroma weights, first for intra and then for inter blocks.</param>
    internal static void ReadSequence(scoped ref MostSignificantBitReader bits, scoped Span<byte> matrices)
    {
        var luma = matrices[..JpegDiscreteCosineTransformOrder.Coefficients];
        if (bits.ReadBit())
        {
            ReadWeights(ref bits, luma);
        }
        else
        {
            DefaultMatrix.CopyTo(luma);
        }

        luma.CopyTo(matrices[JpegDiscreteCosineTransformOrder.Coefficients..MatrixPairBytes]);
        var interLuma = matrices.Slice(MatrixPairBytes, JpegDiscreteCosineTransformOrder.Coefficients);
        if (bits.ReadBit())
        {
            ReadWeights(ref bits, interLuma);
        }
        else
        {
            interLuma.Fill(DefaultInterWeight);
        }

        interLuma.CopyTo(matrices[(MatrixPairBytes + JpegDiscreteCosineTransformOrder.Coefficients)..]);
    }

    /// <summary>Updates any weights present in a quant matrix extension (H.262 6.3.11).</summary>
    /// <param name="bits">The extension following its identifier.</param>
    /// <param name="matrices">The writable luma and chroma weights, first for intra and then for inter blocks.</param>
    internal static void ReadExtension(scoped ref MostSignificantBitReader bits, scoped Span<byte> matrices)
    {
        ReadLumaWeights(ref bits, matrices[..MatrixPairBytes]);
        ReadLumaWeights(ref bits, matrices[MatrixPairBytes..]);
        if (bits.ReadBit())
        {
            ReadWeights(ref bits, matrices[JpegDiscreteCosineTransformOrder.Coefficients..MatrixPairBytes]);
        }

        if (bits.ReadBit())
        {
            ReadWeights(ref bits, matrices[(MatrixPairBytes + JpegDiscreteCosineTransformOrder.Coefficients)..]);
        }
    }

    /// <summary>Gets the quantizer weights for one component's transform.</summary>
    /// <param name="matrices">The complete active matrix storage.</param>
    /// <param name="intra">Whether the block uses intra quantization.</param>
    /// <param name="luma">Whether the block is luminance.</param>
    /// <returns>The block's weights in transform order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> GetMatrix(ReadOnlySpan<byte> matrices, bool intra, bool luma) =>
        matrices.Slice((intra ? 0 : MatrixPairBytes) + (luma ? 0 : JpegDiscreteCosineTransformOrder.Coefficients), JpegDiscreteCosineTransformOrder.Coefficients);

    /// <summary>Reads one matrix in transmission order and stores it in transform order.</summary>
    /// <param name="bits">The transmitted weights.</param>
    /// <param name="destination">The matrix in row-major order.</param>
    /// <exception cref="InvalidDataException">A weight is zero or missing.</exception>
    private static void ReadWeights(scoped ref MostSignificantBitReader bits, scoped Span<byte> destination)
    {
        foreach (var position in JpegDiscreteCosineTransformOrder.Zigzag)
        {
            var weight = (byte)bits.Read(WeightBits);
            if (weight == 0)
            {
                throw new InvalidDataException("Invalid MPEG quantization matrix weight.");
            }

            destination[position] = weight;
        }
    }

    /// <summary>Loads updated luma weights and uses them as the default chroma weights.</summary>
    /// <param name="bits">The luma matrix-present flag and optional weights.</param>
    /// <param name="pair">The luma and chroma weights of one prediction mode.</param>
    private static void ReadLumaWeights(scoped ref MostSignificantBitReader bits, scoped Span<byte> pair)
    {
        if (!bits.ReadBit())
        {
            return;
        }

        var luma = pair[..JpegDiscreteCosineTransformOrder.Coefficients];
        ReadWeights(ref bits, luma);
        luma.CopyTo(pair[JpegDiscreteCosineTransformOrder.Coefficients..]);
    }
}
