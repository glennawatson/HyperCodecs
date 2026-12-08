// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Pict;

/// <summary>Reads and renders QuickDraw picture resources and files.</summary>
internal static class PictImage
{
    /// <summary>The preamble that precedes resources stored in standalone PICT files.</summary>
    private const int FileHeaderSize = 512;

    /// <summary>The size word and fixed frame rectangle before any operation codes.</summary>
    private const int FrameHeaderSize = 10;

    /// <summary>The payload length common to both version 2 header variants.</summary>
    private const int VersionTwoHeaderSize = 24;

    /// <summary>The terminating operation code in both picture versions.</summary>
    private const ushort EndPicture = 0x00FF;

    /// <summary>The required second operation code in version 2 pictures.</summary>
    private const ushort HeaderOperationCode = 0x0C00;

    /// <summary>The version 1 flags as a two-byte big-endian word.</summary>
    private const ushort VersionOneWord = 0x1101;

    /// <summary>Gets the byte-sized version 1 marker.</summary>
    private static ReadOnlySpan<byte> VersionOne => [0x11, 0x01];

    /// <summary>Gets the word-sized version 2 marker.</summary>
    private static ReadOnlySpan<byte> VersionTwo => [0x00, 0x11, 0x02, 0xFF];

    /// <summary>Checks for a version marker in the resource or file header.</summary>
    /// <param name="source">The possible PICT file or raw resource.</param>
    /// <returns>Whether a supported version marker occurs at a header position.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        HasVersion(source) || (source.Length >= FileHeaderSize && HasVersion(source[FileHeaderSize..]));

    /// <summary>Reads the QuickDraw frame size, without using the optional resolution fields.</summary>
    /// <param name="source">The PICT file or raw resource.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The size at one pixel per QuickDraw unit.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var reader = new PictReader(GetResource(source));
        return ReadHeader(ref reader).Size;
    }

    /// <summary>Renders the picture at one output pixel per QuickDraw coordinate.</summary>
    /// <param name="source">The PICT file or raw resource.</param>
    /// <param name="destination">A nonoverlapping buffer large enough for the packed RGBA frame.</param>
    /// <param name="cancellationToken">Cancels record parsing and rendering.</param>
    /// <returns>The dimensions of the output frame.</returns>
    /// <exception cref="ArgumentException">The output overlaps the picture data.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The output is too short.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var picture = GetResource(source.Span);
        var reader = new PictReader(picture);
        var header = ReadHeader(ref reader);
        var size = header.Size;
        var byteCount = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        destination = destination[..byteCount];
        if (picture.Overlaps(destination))
        {
            throw new ArgumentException("PICT input and output must not overlap.", nameof(destination));
        }

        var canvas = new PictCanvas(destination, header.Frame, cancellationToken);
        Play(ref reader, ref canvas, header.VersionTwo);
        return size;
    }

    /// <summary>Checks for a supported version marker after the frame rectangle.</summary>
    /// <param name="source">The candidate resource including the frame rectangle.</param>
    /// <returns>Whether the marker matches a known QuickDraw picture version.</returns>
    private static bool HasVersion(ReadOnlySpan<byte> source) =>
        source.Length >= FrameHeaderSize
        && (source[FrameHeaderSize..].StartsWith(VersionOne) || source[FrameHeaderSize..].StartsWith(VersionTwo));

    /// <summary>Removes the file preamble if present.</summary>
    /// <param name="source">The PICT file or resource.</param>
    /// <returns>The resource starting at the size word and frame.</returns>
    /// <exception cref="InvalidDataException">Neither header position has a supported version marker.</exception>
    private static ReadOnlySpan<byte> GetResource(ReadOnlySpan<byte> source)
    {
        if (HasVersion(source))
        {
            return source;
        }

        return source.Length >= FileHeaderSize && HasVersion(source[FileHeaderSize..])
            ? source[FileHeaderSize..]
            : throw new InvalidDataException("Missing a QuickDraw PICT version marker.");
    }

    /// <summary>Checks the frame dimensions and skips the full version header.</summary>
    /// <param name="reader">The reader positioned at the start of a recognized resource.</param>
    /// <returns>The validated frame and operation code version.</returns>
    /// <exception cref="InvalidDataException">The frame is invalid or the version 2 header is missing or truncated.</exception>
    private static PictHeader ReadHeader(ref PictReader reader)
    {
        // The size word wraps for resources larger than 64 KiB; playback ends at EndPic instead.
        reader.Skip(sizeof(ushort));
        var frame = reader.ReadRectangle();
        var versionTwo = reader.ReadWord() != VersionOneWord;
        if (versionTwo)
        {
            reader.Skip(sizeof(ushort));
            if (reader.ReadWord() != HeaderOperationCode)
            {
                throw new InvalidDataException("Missing the PICT 2 HeaderOp.");
            }

            reader.Skip(VersionTwoHeaderSize);
        }

        var size = new ImageSize(frame.Width, frame.Height);
        _ = size.RedGreenBlueAlphaByteCount;
        return new(frame, size, versionTwo);
    }

    /// <summary>Executes operation code records through the required EndPic.</summary>
    /// <param name="reader">The reader after the picture header.</param>
    /// <param name="canvas">The current graphics state and destination.</param>
    /// <param name="versionTwo">Whether operation code words require alignment.</param>
    private static void Play(ref PictReader reader, ref PictCanvas canvas, bool versionTwo)
    {
        var operationCode = reader.ReadOperationCode(versionTwo);
        while (operationCode != EndPicture)
        {
            canvas.CancellationToken.ThrowIfCancellationRequested();
            PictOperationCodes.Play(operationCode, ref reader, ref canvas, versionTwo);
            operationCode = reader.ReadOperationCode(versionTwo);
        }
    }

    /// <summary>The frame and operation code version shared by header inspection and rendering.</summary>
    /// <param name="Frame">The picture bounds in QuickDraw coordinates.</param>
    /// <param name="Size">The validated raster dimensions.</param>
    /// <param name="VersionTwo">Whether the picture uses word-sized operation codes.</param>
    private readonly record struct PictHeader(PictRectangle Frame, ImageSize Size, bool VersionTwo);
}
