// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Text;
using System.Security.Cryptography;

namespace HyperCodecs.Images.Radiance;

/// <summary>Reads Radiance file identification, metadata and resolution.</summary>
internal static class RadianceHeader
{
    /// <summary>Reads the header and advances to the first scanline.</summary>
    /// <param name="source">The encoded file, advanced past the resolution line.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The dimensions and scanline orientation.</returns>
    /// <exception cref="InvalidDataException">The signature, header or resolution is malformed.</exception>
    internal static RadianceLayout Read(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var signature = ReadLine(ref source, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(signature, "#?RADIANCE"u8)
            && !CryptographicOperations.FixedTimeEquals(signature, "#?RGBE"u8))
        {
            throw new InvalidDataException("The Radiance image signature is missing.");
        }

        ReadFormat(ref source, cancellationToken);
        var resolution = ReadLine(ref source, cancellationToken);
        var major = ReadAxis(ref resolution, cancellationToken);
        var minor = ReadAxis(ref resolution, cancellationToken);
        if (major.IsHorizontal == minor.IsHorizontal || !resolution.Trim(" \t"u8).IsEmpty)
        {
            throw new InvalidDataException("The Radiance resolution must specify one X and one Y axis.");
        }

        return new(major, minor);
    }

    /// <summary>Checks the optional format assignment.</summary>
    /// <param name="source">The header variables, advanced past the terminating blank line.</param>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <exception cref="InvalidDataException">There is more than one format assignment.</exception>
    /// <exception cref="NotSupportedException">The format is not RGBE.</exception>
    private static void ReadFormat(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var hasFormat = false;
        var line = ReadLine(ref source, cancellationToken);
        while (!line.IsEmpty)
        {
            var formatKey = "FORMAT="u8;
            if (line.StartsWith(formatKey))
            {
                if (hasFormat)
                {
                    throw new InvalidDataException("The Radiance header has more than one format assignment.");
                }

                var format = line[formatKey.Length..].Trim(" \t"u8);
                if (!format.SequenceEqual("32-bit_rle_rgbe"u8))
                {
                    throw new NotSupportedException("Only the Radiance RGBE pixel format is supported.");
                }

                hasFormat = true;
            }

            line = ReadLine(ref source, cancellationToken);
        }
    }

    /// <summary>Reads one signed axis and its positive pixel count.</summary>
    /// <param name="source">The resolution line, advanced past this axis.</param>
    /// <param name="cancellationToken">Cancels resolution parsing.</param>
    /// <returns>The axis direction and length.</returns>
    /// <exception cref="InvalidDataException">The axis is malformed.</exception>
    private static RadianceAxis ReadAxis(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const int AxisTokenLength = 2;
        source = source.TrimStart(" \t"u8);
        if (source.Length <= AxisTokenLength
            || source[0] is not ((byte)'+' or (byte)'-')
            || source[1] is not ((byte)'X' or (byte)'Y')
            || !IsSeparator(source[AxisTokenLength]))
        {
            throw new InvalidDataException("The Radiance resolution has an invalid axis.");
        }

        var horizontal = source[1] == (byte)'X';
        var reversed = horizontal ? source[0] == (byte)'-' : source[0] == (byte)'+';
        source = source[AxisTokenLength..].TrimStart(" \t"u8);
        var length = ReadAxisLength(ref source, cancellationToken);
        return new(horizontal, reversed, length);
    }

    /// <summary>Reads an unsigned decimal dimension followed by whitespace or the line end.</summary>
    /// <param name="source">The remaining resolution tokens, starting at the dimension.</param>
    /// <param name="cancellationToken">Cancels dimension parsing.</param>
    /// <returns>The dimension in pixels.</returns>
    /// <exception cref="InvalidDataException">The dimension is malformed or out of range.</exception>
    private static int ReadAxisLength(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.IsEmpty || source[0] is < (byte)'0' or > (byte)'9'
            || !Utf8Parser.TryParse(source, out int length, out var consumed)
            || length <= 0
            || (consumed < source.Length && !IsSeparator(source[consumed])))
        {
            throw new InvalidDataException("The Radiance resolution has an invalid dimension.");
        }

        source = source[consumed..];
        return length;
    }

    /// <summary>Identifies a space or tab between resolution tokens.</summary>
    /// <param name="value">The byte to test.</param>
    /// <returns>Whether the byte separates tokens.</returns>
    private static bool IsSeparator(byte value) => value is (byte)' ' or (byte)'\t';

    /// <summary>Reads an LF or CRLF terminated header line.</summary>
    /// <param name="source">The remaining input, advanced past this line.</param>
    /// <param name="cancellationToken">Cancels line parsing.</param>
    /// <returns>The line without its terminator.</returns>
    /// <exception cref="InvalidDataException">The line terminator is missing.</exception>
    private static ReadOnlySpan<byte> ReadLine(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var end = source.IndexOf((byte)'\n');
        if (end < 0)
        {
            throw new InvalidDataException("The Radiance image header is truncated.");
        }

        var line = source[..end];
        source = source[(end + 1)..];
        return !line.IsEmpty && line[^1] == (byte)'\r' ? line[..^1] : line;
    }
}
