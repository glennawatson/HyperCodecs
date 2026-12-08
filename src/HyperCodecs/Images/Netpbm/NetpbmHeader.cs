// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Reads classic Portable Anymap and PAM headers.</summary>
internal static class NetpbmHeader
{
    /// <summary>The length of the opening format identifier.</summary>
    private const int MagicLength = sizeof(ushort);

    /// <summary>The raster storage of P1 through P6, in format order.</summary>
    private static readonly NetpbmRasterKind[] ClassicKinds =
    [
        NetpbmRasterKind.PlainBitmap,
        NetpbmRasterKind.PlainSamples,
        NetpbmRasterKind.PlainSamples,
        NetpbmRasterKind.PackedBitmap,
        NetpbmRasterKind.RawSamples,
        NetpbmRasterKind.RawSamples,
    ];

    /// <summary>Checks the format identifier without parsing the header.</summary>
    /// <param name="source">The proposed Netpbm stream.</param>
    /// <returns>Whether the stream starts with a P1 to P7 identifier.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source)
    {
        if (source.Length < MagicLength || source[0] != (byte)'P' || source[1] is < (byte)'1' or > (byte)'7')
        {
            return false;
        }

        return source.Length == MagicLength || NetpbmTokens.IsWhitespace(source[MagicLength]) || source[MagicLength] == (byte)'#';
    }

    /// <summary>Reads a header and leaves the remaining span at its first pixel.</summary>
    /// <param name="source">The image bytes, starting with a matching identifier.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The image layout.</returns>
    internal static NetpbmLayout Read(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var magic = source[1];
        source = source[MagicLength..];
        return magic == (byte)'7' ? PamHeader.Read(ref source, cancellationToken) : ReadClassic(ref source, magic, cancellationToken);
    }

    /// <summary>Parses the header shared by PBM, PGM and PPM.</summary>
    /// <param name="source">The bytes following the format identifier.</param>
    /// <param name="magic">The format number as ASCII.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The image layout.</returns>
    /// <exception cref="InvalidDataException">A dimension or maximum sample is zero.</exception>
    private static NetpbmLayout ReadClassic(ref ReadOnlySpan<byte> source, byte magic, CancellationToken cancellationToken)
    {
        var width = NetpbmTokens.ReadNumber(ref source, int.MaxValue, cancellationToken);
        var height = NetpbmTokens.ReadNumber(ref source, int.MaxValue, cancellationToken);
        var bitmap = magic is (byte)'1' or (byte)'4';
        var maximum = bitmap ? 1 : NetpbmTokens.ReadNumber(ref source, ushort.MaxValue, cancellationToken);
        if (width == 0 || height == 0 || maximum == 0)
        {
            throw new InvalidDataException("Netpbm dimensions and the maximum sample must be positive.");
        }

        NetpbmTokens.SkipRasterSeparator(ref source);
        var redGreenBlue = magic is (byte)'3' or (byte)'6';
        var depth = redGreenBlue ? NetpbmLayout.RedGreenBlueDepth : NetpbmLayout.GrayDepth;
        var tuple = redGreenBlue ? NetpbmTuple.RedGreenBlue : NetpbmTuple.Gray;
        return new(new(width, height), depth, maximum, ClassicKind(magic), tuple);
    }

    /// <summary>Distinguishes compact raw rasters from ASCII rasters.</summary>
    /// <param name="magic">The format number as ASCII.</param>
    /// <returns>The storage kind.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static NetpbmRasterKind ClassicKind(byte magic) => ClassicKinds[magic - (byte)'1'];
}
