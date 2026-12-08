// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg;

/// <summary>The JPEG frame layout and colour interpretation.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="Precision">The number of bits in a component sample.</param>
/// <param name="Components">The number of components.</param>
/// <param name="Color">The component colour encoding.</param>
/// <param name="Process">The start-of-frame marker.</param>
/// <param name="HasJfif">Whether an APP0 JFIF marker identifies the colour layout.</param>
/// <param name="ComponentsOffset">The offset of the first component descriptor.</param>
/// <param name="DnlMarkerEnd">The offset immediately after the post-scan DNL marker, or zero when absent.</param>
/// <param name="AdobeTransform">The APP14 colour transform, or -1 if no Adobe marker was present.</param>
internal readonly record struct JpegHeader(
    ImageSize Size,
    int Precision,
    int Components,
    JpegColor Color,
    JpegMarker Process,
    bool HasJfif,
    int ComponentsOffset,
    int DnlMarkerEnd,
    int AdobeTransform)
{
    /// <summary>The length of a component definition.</summary>
    internal const int ComponentBytes = 3;

    /// <summary>The marker bit mask that identifies the high nibble.</summary>
    internal const int NibbleBits = 4;

    /// <summary>The mask of a four-bit field.</summary>
    internal const int NibbleMask = 0x0F;

    /// <summary>The JPEG start-of-image word.</summary>
    private const ushort Signature = 0xFFD8;

    /// <summary>The minimum frame segment payload length.</summary>
    private const int FramePrefix = 6;

    /// <summary>The byte offset of image width in the frame header.</summary>
    private const int WidthOffset = 3;

    /// <summary>The byte offset of image height in the frame header.</summary>
    private const int HeightOffset = 1;

    /// <summary>The byte offset of the number of components in the frame header.</summary>
    private const int ComponentCountOffset = 5;

    /// <summary>The quantisation table selector offset within a component descriptor.</summary>
    private const int TableSelectorOffset = ComponentBytes - 1;

    /// <summary>The maximum component sampling factor.</summary>
    private const int MaximumSampling = 4;

    /// <summary>The offset of the colour transform in Adobe APP14.</summary>
    private const int AdobeTransformOffset = 11;

    /// <summary>The component precision of baseline JPEG.</summary>
    private const int BytePrecision = 8;

    /// <summary>Checks the start-of-image marker.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the marker matches.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) => source.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(source) == Signature;

    /// <summary>Reads the frame and any Adobe colour marker preceding its first scan.</summary>
    /// <param name="source">The encoded JPEG.</param>
    /// <param name="sizeOnly">Whether to stop at the frame header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The JPEG layout.</returns>
    /// <exception cref="InvalidDataException">The image is missing a required marker or segment.</exception>
    internal static JpegHeader Read(ReadOnlySpan<byte> source, bool sizeOnly, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var frame = ReadOnlySpan<byte>.Empty;
        var process = default(JpegMarker);
        var componentsOffset = 0;
        var sourceLength = source.Length;
        var adobe = -1;
        var jfif = false;
        if (!Matches(source))
        {
            throw new InvalidDataException("JPEG is missing its start-of-image marker.");
        }

        var mayHaveDefineNumberOfLines = JpegLineCount.MayHaveMarker(source);
        source = source[sizeof(ushort)..];
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = ReadMarker(ref source);
            if (marker == JpegMarker.StartOfScan)
            {
                var lines = ResolveLines(frame, source, sourceLength, mayHaveDefineNumberOfLines, cancellationToken);
                return ParseFrame(frame, process, componentsOffset, adobe, jfif, lines);
            }

            HandleStandalone(marker);
            var segment = ReadSegment(ref source);
            if (IsFrame(marker))
            {
                frame = ReadFrame(marker, frame, segment);
                process = marker;
                componentsOffset = sourceLength - source.Length - frame.Length + FramePrefix;
                var height = BinaryPrimitives.ReadUInt16BigEndian(frame[HeightOffset..]);
                if (sizeOnly && height != 0 && !mayHaveDefineNumberOfLines)
                {
                    return ParseFrame(frame, process, componentsOffset, adobe, jfif, new(height, 0));
                }
            }

            adobe = ReadAdobeTransform(marker, segment, adobe);
            jfif |= marker == JpegMarker.Application0 && segment.StartsWith("JFIF\0"u8);
        }

        throw new InvalidDataException("JPEG is missing a frame or scan.");
    }

    /// <summary>Reads a baseline frame header provided separately from its scan.</summary>
    /// <param name="segment">The start-of-frame payload without the marker or length.</param>
    /// <param name="offset">The position of the payload in the original input.</param>
    /// <returns>The frame header with component offsets relative to that input.</returns>
    /// <exception cref="InvalidDataException">The frame lacks a header or a nonzero height.</exception>
    internal static JpegHeader ReadMarkerless(ReadOnlySpan<byte> segment, int offset)
    {
        const JpegMarker Process = JpegMarker.StartOfFrame0;
        var frame = ReadFrame(Process, [], segment);
        var height = BinaryPrimitives.ReadUInt16BigEndian(frame[HeightOffset..]);
        if (height == 0)
        {
            throw new InvalidDataException("A markerless JPEG frame must declare its height.");
        }

        return ParseFrame(frame, Process, offset + FramePrefix, -1, false, new(height, 0));
    }

    /// <summary>Tests whether a marker introduces a JPEG frame.</summary>
    /// <param name="marker">The marker.</param>
    /// <returns>Whether it belongs to the SOF family.</returns>
    internal static bool IsFrame(JpegMarker marker) => marker is >= JpegMarker.StartOfFrame0 and <= JpegMarker.StartOfFrame15
        && (byte)marker is not (0xC4 or 0xC8 or 0xCC);

    /// <summary>Reads a marker following an optional fill run.</summary>
    /// <param name="source">The unread bytes.</param>
    /// <returns>The marker code.</returns>
    /// <exception cref="InvalidDataException">A marker was expected but not found.</exception>
    internal static JpegMarker ReadMarker(ref ReadOnlySpan<byte> source)
    {
        if (!TryReadMarker(ref source, out var marker))
        {
            throw new InvalidDataException("Invalid JPEG marker.");
        }

        return marker;
    }

    /// <summary>Reads a marker after any fill bytes, without confusing a stuffed byte with a marker (T.81 B.1.1.2).</summary>
    /// <param name="source">The bytes at the next marker, advanced only on success.</param>
    /// <param name="marker">The marker code.</param>
    /// <returns>Whether the marker was read.</returns>
    internal static bool TryReadMarker(ref ReadOnlySpan<byte> source, out JpegMarker marker)
    {
        marker = default;
        if (source.Length <= 1 || source[0] != byte.MaxValue)
        {
            return false;
        }

        // Only scan for the end of a fill run when the second byte is also 0xFF.
        var index = source[1] == byte.MaxValue ? source[1..].IndexOfAnyExcept(byte.MaxValue) + 1 : 1;
        if (index == 0 || source[index] == 0)
        {
            return false;
        }

        marker = (JpegMarker)source[index];
        source = source[(index + 1)..];
        return true;
    }

    /// <summary>Reads a big-endian length-prefixed marker segment.</summary>
    /// <param name="source">The unread bytes after the marker.</param>
    /// <returns>The segment excluding its length.</returns>
    /// <exception cref="InvalidDataException">The segment length is missing or invalid.</exception>
    internal static ReadOnlySpan<byte> ReadSegment(scoped ref ReadOnlySpan<byte> source)
    {
        if (!TryReadSegment(ref source, out var segment))
        {
            throw new InvalidDataException(source.Length < sizeof(ushort) ? "Missing JPEG segment length." : "Invalid JPEG segment length.");
        }

        return segment;
    }

    /// <summary>Reads the payload of a length-prefixed marker segment (T.81 B.1.1.4).</summary>
    /// <param name="source">The bytes after the marker, advanced only on success.</param>
    /// <param name="segment">The payload without the length field.</param>
    /// <returns>Whether the payload fits in the source.</returns>
    internal static bool TryReadSegment(scoped ref ReadOnlySpan<byte> source, out ReadOnlySpan<byte> segment)
    {
        segment = default;
        if (source.Length < sizeof(ushort))
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(source);
        if (length < sizeof(ushort) || length > source.Length)
        {
            return false;
        }

        segment = source[sizeof(ushort)..length];
        source = source[length..];
        return true;
    }

    /// <summary>Reads the first component's quantisation selector from a discrete cosine transform frame header (T.81 B.2.2).</summary>
    /// <param name="frame">The frame payload.</param>
    /// <param name="process">The frame's coding process.</param>
    /// <param name="selector">The first component's table identifier.</param>
    /// <param name="allowWide">Whether the frame precision permits 16-bit table entries.</param>
    /// <returns>Whether the primary selector was read from a supported discrete cosine transform frame.</returns>
    internal static bool TryReadPrimaryTable(ReadOnlySpan<byte> frame, JpegMarker process, out int selector, out bool allowWide)
    {
        selector = -1;
        allowWide = false;
        if (process is not (JpegMarker.StartOfFrame0 or JpegMarker.StartOfFrame1 or JpegMarker.StartOfFrame2 or JpegMarker.StartOfFrame9 or JpegMarker.StartOfFrame10)
            || frame.Length < FramePrefix + ComponentBytes || frame.Length != FramePrefix + (frame[ComponentCountOffset] * ComponentBytes)
            || !SupportsPrecision(process, frame[0]))
        {
            return false;
        }

        selector = frame[FramePrefix + TableSelectorOffset];
        allowWide = frame[0] != BytePrecision;
        return selector < JpegQuantisation.TableCount;
    }

    /// <summary>Checks for standalone markers that cannot appear before the first scan.</summary>
    /// <param name="marker">The marker code after SOI.</param>
    /// <returns>Whether the marker cannot appear before SOS.</returns>
    internal static bool IsUnexpectedBeforeScan(JpegMarker marker) => marker is JpegMarker.StartOfImage or JpegMarker.EndOfImage
        or (>= JpegMarker.DefineRestart0 and <= JpegMarker.DefineRestart7);

    /// <summary>Reads the restart interval specified by a DRI segment.</summary>
    /// <param name="segment">The marker payload.</param>
    /// <returns>The interval in minimum coded units.</returns>
    /// <exception cref="InvalidDataException">The restart interval payload is not exactly two bytes.</exception>
    internal static int ReadRestartInterval(ReadOnlySpan<byte> segment) => segment.Length == sizeof(ushort)
        ? BinaryPrimitives.ReadUInt16BigEndian(segment)
        : throw new InvalidDataException("Invalid JPEG restart interval segment.");

    /// <summary>Rejects markers that cannot occur in the header segments.</summary>
    /// <param name="marker">The next marker.</param>
    /// <exception cref="InvalidDataException">The marker cannot appear before the image scans.</exception>
    private static void HandleStandalone(JpegMarker marker)
    {
        if (IsUnexpectedBeforeScan(marker))
        {
            throw new InvalidDataException("Unexpected JPEG marker before the first scan.");
        }
    }

    /// <summary>Resolves the number of lines before laying out any sample storage.</summary>
    /// <param name="frame">The frame header payload.</param>
    /// <param name="source">The bytes starting at the first scan's segment length.</param>
    /// <param name="length">The complete JPEG length.</param>
    /// <param name="mayHaveDefineNumberOfLines">Whether marker bytes for DNL occur in the image.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>The effective image height and location of any DNL marker.</returns>
    /// <exception cref="InvalidDataException">The first scan precedes the frame header.</exception>
    private static JpegLineCount ResolveLines(
        ReadOnlySpan<byte> frame,
        ReadOnlySpan<byte> source,
        int length,
        bool mayHaveDefineNumberOfLines,
        CancellationToken cancellationToken)
    {
        if (frame.IsEmpty)
        {
            throw new InvalidDataException("JPEG scan precedes its frame header.");
        }

        var height = BinaryPrimitives.ReadUInt16BigEndian(frame[HeightOffset..]);
        return mayHaveDefineNumberOfLines || height == 0
            ? JpegLineCount.Read(source, length, height, cancellationToken)
            : new(height, 0);
    }

    /// <summary>Reads the colour transform from an Adobe APP14 segment.</summary>
    /// <param name="marker">The segment's marker.</param>
    /// <param name="segment">The segment payload.</param>
    /// <param name="previous">The previously declared transform, or -1.</param>
    /// <returns>The effective Adobe transform code.</returns>
    private static int ReadAdobeTransform(JpegMarker marker, ReadOnlySpan<byte> segment, int previous) =>
        marker == JpegMarker.Application14 && segment.Length > AdobeTransformOffset && segment.StartsWith("Adobe"u8)
            ? segment[AdobeTransformOffset]
            : previous;

    /// <summary>Checks that the frame process is supported and unique.</summary>
    /// <param name="marker">The frame marker.</param>
    /// <param name="previous">The previous frame header if present.</param>
    /// <param name="segment">The new frame header.</param>
    /// <returns>The validated header.</returns>
    /// <exception cref="InvalidDataException">The frame header is incomplete or repeated.</exception>
    /// <exception cref="NotSupportedException">The JPEG coding process is not supported.</exception>
    private static ReadOnlySpan<byte> ReadFrame(JpegMarker marker, ReadOnlySpan<byte> previous, ReadOnlySpan<byte> segment)
    {
        if (marker is not (>= JpegMarker.StartOfFrame0 and <= JpegMarker.StartOfFrame3 or JpegMarker.StartOfFrame9))
        {
            throw new NotSupportedException("The JPEG coding process is not supported.");
        }

        if (!previous.IsEmpty || segment.Length < FramePrefix)
        {
            throw new InvalidDataException("Missing or repeated JPEG frame header.");
        }

        return segment;
    }

    /// <summary>Checks the dimensions and interprets the component descriptors.</summary>
    /// <param name="frame">The frame header.</param>
    /// <param name="process">The coding process.</param>
    /// <param name="componentsOffset">The offset of the first component descriptor.</param>
    /// <param name="adobe">The Adobe transform code, or -1 when absent.</param>
    /// <param name="jfif">Whether the stream carries a JFIF marker.</param>
    /// <param name="lines">The effective height and location of its DNL marker if any.</param>
    /// <returns>The JPEG layout.</returns>
    /// <exception cref="InvalidDataException">The frame header declares invalid dimensions or descriptors.</exception>
    /// <exception cref="NotSupportedException">The sample depth or component count is not supported.</exception>
    private static JpegHeader ParseFrame(ReadOnlySpan<byte> frame, JpegMarker process, int componentsOffset, int adobe, bool jfif, JpegLineCount lines)
    {
        var components = frame[ComponentCountOffset];
        var size = new ImageSize(BinaryPrimitives.ReadUInt16BigEndian(frame[WidthOffset..]), lines.Height);
        if (size.Width == 0 || frame.Length != FramePrefix + (components * ComponentBytes))
        {
            throw new InvalidDataException("Invalid JPEG frame dimensions or component descriptors.");
        }

        if (!SupportsPrecision(process, frame[0]) || components is < 1 or > 0x4)
        {
            throw new NotSupportedException("The JPEG image height, sample depth or component count is not supported.");
        }

        var descriptors = frame[FramePrefix..];
        ValidateSampling(descriptors);
        return new(size, frame[0], components, GetColor(descriptors, components, adobe), process, jfif, componentsOffset, lines.MarkerEnd, adobe);
    }

    /// <summary>Checks the frame's sample precision against its coding process.</summary>
    /// <param name="process">The coding process marker.</param>
    /// <param name="precision">The number of bits in one sample.</param>
    /// <returns>Whether the frame uses a legal precision for its process.</returns>
    private static bool SupportsPrecision(JpegMarker process, int precision)
    {
        const int MinimumPrecision = 2;
        const int ExtendedPrecision = 12;
        const int MaximumPrecision = 16;
        return process switch
        {
            JpegMarker.StartOfFrame0 => precision == BytePrecision,
            JpegMarker.StartOfFrame3 => precision is >= MinimumPrecision and <= MaximumPrecision,
            _ => precision is BytePrecision or ExtendedPrecision,
        };
    }

    /// <summary>Determines the colour encoding using the Adobe code and component IDs.</summary>
    /// <param name="descriptors">The frame component descriptors.</param>
    /// <param name="components">The number of components.</param>
    /// <param name="adobe">The Adobe transform code or -1.</param>
    /// <returns>The component interpretation.</returns>
    private static JpegColor GetColor(ReadOnlySpan<byte> descriptors, int components, int adobe)
    {
        const int ThreeComponents = 3;
        const int ThirdComponent = ComponentBytes + ComponentBytes;
        const int AdobeLumaChromaBlack = 2;
        return components switch
        {
            1 => JpegColor.Gray,
            ThreeComponents when adobe == 0 => JpegColor.RedGreenBlue,
            ThreeComponents when descriptors[0] == 'R' && descriptors[ComponentBytes] == 'G' && descriptors[ThirdComponent] == 'B' => JpegColor.RedGreenBlue,
            ThreeComponents => JpegColor.LumaChroma,
            _ when adobe == AdobeLumaChromaBlack => JpegColor.LumaChromaBlack,
            _ when adobe == 0 => JpegColor.AdobeCyanMagentaYellowBlack,
            _ => JpegColor.CyanMagentaYellowBlack,
        };
    }

    /// <summary>Validates both sampling factors of every component.</summary>
    /// <param name="components">The frame component descriptors.</param>
    /// <exception cref="InvalidDataException">A sampling factor is out of range.</exception>
    private static void ValidateSampling(ReadOnlySpan<byte> components)
    {
        for (var index = 1; index < components.Length; index += ComponentBytes)
        {
            var horizontal = components[index] >> NibbleBits;
            var vertical = components[index] & NibbleMask;
            if (horizontal is < 1 or > MaximumSampling || vertical is < 1 or > MaximumSampling)
            {
                throw new InvalidDataException("Invalid JPEG sampling factor.");
            }
        }
    }
}
