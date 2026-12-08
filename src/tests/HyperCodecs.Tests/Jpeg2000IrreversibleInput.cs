// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Reuses an original grayscale codeword with an irreversible QCD marker.</summary>
internal static class Jpeg2000IrreversibleInput
{
    /// <summary>The wire code for the COD marker.</summary>
    private const ushort CodingStyleDefault = 0xFF52;

    /// <summary>The high bits of the reversible exponent byte (T.800 Table A.29).</summary>
    private const byte ExponentMask = 0xF8;

    /// <summary>The shift from reversible exponent bits into the two-byte step word.</summary>
    private const int ExtraByte = 8;

    /// <summary>Writes an irreversible single-band codestream without changing its coded magnitudes.</summary>
    /// <param name="source">The released zero-decomposition grayscale codestream.</param>
    /// <param name="style">A scalar-derived or scalar-expounded quantization style.</param>
    /// <param name="cancellationToken">Cancels reading the source markers.</param>
    /// <returns>The adjusted codestream.</returns>
    internal static byte[] Build(ReadOnlySpan<byte> source, byte style, CancellationToken cancellationToken)
    {
        const int LossyQuantizationDefaultLength = 1 + sizeof(ushort);
        var layout = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, cancellationToken);
        var quantizationDefault = main.QuantizationOffset;
        var output = new byte[source.Length + 1];
        source[..quantizationDefault].CopyTo(output);
        output[FindWaveletField(source, layout.Position, quantizationDefault, cancellationToken)] = 0;
        BinaryPrimitives.WriteInt16BigEndian(output.AsSpan(quantizationDefault - sizeof(ushort)), sizeof(ushort) + LossyQuantizationDefaultLength);
        output[quantizationDefault] = (byte)(source[quantizationDefault] | style);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(quantizationDefault + 1), (ushort)((source[quantizationDefault + 1] & ExponentMask) << ExtraByte));
        source[(quantizationDefault + main.QuantizationLength)..].CopyTo(output.AsSpan(quantizationDefault + LossyQuantizationDefaultLength));
        return output;
    }

    /// <summary>Finds the transform selector at the end of the source's COD marker.</summary>
    /// <param name="source">The validated JPEG 2000 codestream.</param>
    /// <param name="start">The first marker after SIZ.</param>
    /// <param name="end">The start of the QCD payload.</param>
    /// <param name="cancellationToken">Cancels traversing marker segments.</param>
    /// <returns>The position of the wavelet selector.</returns>
    /// <exception cref="InvalidDataException">The source fixture has no COD before QCD.</exception>
    private static int FindWaveletField(ReadOnlySpan<byte> source, int start, int end, CancellationToken cancellationToken)
    {
        var cursor = start;
        while (cursor < end)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]);
            cursor += sizeof(ushort);
            var length = BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]);
            cursor += length;
            if (marker == CodingStyleDefault)
            {
                return cursor - 1;
            }
        }

        throw new InvalidDataException("The fixture's COD marker must precede QCD.");
    }
}
