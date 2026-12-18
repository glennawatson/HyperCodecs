// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Reads T.87 JPEG-LS interchange streams with grey or RGB samples.</summary>
internal static class JpegLsImage
{
    /// <summary>The LSE identifier for extended image dimensions.</summary>
    private const byte Oversize = 4;

    /// <summary>The largest field length encoded by an LSE sizing or DRI marker.</summary>
    private const int MaximumIntegerLength = 4;

    /// <summary>The bits in a byte when composing variable-width fields.</summary>
    private const int ByteBits = 8;

    /// <summary>The size of the oversize segment header before the dimension fields.</summary>
    private const int OversizeHeaderBytes = 2;

    /// <summary>Recognizes JPEG-LS without taking over ordinary JPEG streams.</summary>
    /// <param name="source">The prospective interchange stream.</param>
    /// <param name="cancellationToken">Cancels marker inspection.</param>
    /// <returns>Whether the stream starts with a JPEG-LS frame.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        JpegLsMarkers.Matches(source, cancellationToken);

    /// <summary>Reads the dimensions without decoding the scan.</summary>
    /// <param name="source">The JPEG-LS interchange stream.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>The image dimensions.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var markers = new JpegLsMarkers(source);
        var headers = ReadHeaders(ref markers, cancellationToken);
        return headers.Frame.Size;
    }

    /// <summary>Decodes an interchange stream into a caller-owned packed RGBA8 buffer.</summary>
    /// <param name="source">The JPEG-LS interchange stream.</param>
    /// <param name="destination">The caller-owned output buffer.</param>
    /// <param name="cancellationToken">Cancels parsing and reconstruction.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="InvalidDataException">The image does not supply exactly one scan for each component.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var markers = new JpegLsMarkers(source);
        var headers = ReadHeaders(ref markers, cancellationToken);
        var size = headers.Frame.Size;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, size.RedGreenBlueAlphaByteCount, nameof(destination));

        var seen = DecodeScans(ref markers, destination, headers, cancellationToken);
        if (seen != (1 << headers.Frame.Count) - 1)
        {
            throw new InvalidDataException("The JPEG-LS image does not supply every frame component.");
        }

        return size;
    }

    /// <summary>Reads the frame, parameters and application segments up to the first scan marker.</summary>
    /// <param name="markers">The marker reader following SOI.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>The effective frame and coding presets before the first scan.</returns>
    /// <exception cref="InvalidDataException">The frame header is missing or duplicated.</exception>
    private static JpegLsHeaders ReadHeaders(scoped ref JpegLsMarkers markers, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        JpegLsHeaders result = default;
        for (var marker = markers.ReadMarker(); marker != JpegLsMarkers.Scan; marker = markers.ReadMarker())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (marker == JpegLsMarkers.Frame)
            {
                if (result.Frame.Count != 0)
                {
                    throw new InvalidDataException("The JPEG-LS image contains more than one frame header.");
                }

                result = result with { Frame = JpegLsFrame.Read(markers.ReadSegment()) };
                continue;
            }

            result = ReadAuxiliary(ref markers, marker, result);
        }

        if (result.Frame.Count == 0)
        {
            throw new InvalidDataException("The JPEG-LS frame header is missing.");
        }

        var size = ResolveSize(result.Frame.Size, result.ExtendedSize);
        if (size.Height == 0)
        {
            result = ReadDelayedHeight(markers, size, result, cancellationToken);
            return result;
        }

        return result with { Frame = result.Frame with { Size = size } };
    }

    /// <summary>Resolves normal or extended dimensions without reading the entropy segment.</summary>
    /// <param name="frame">The frame dimensions.</param>
    /// <param name="extended">The dimensions from the LSE extension, if present.</param>
    /// <returns>The image dimensions.</returns>
    /// <exception cref="InvalidDataException">The image width is missing.</exception>
    private static ImageSize ResolveSize(ImageSize frame, ImageSize extended)
    {
        var width = ResolveDimension(frame.Width, extended.Width);
        if (width == 0)
        {
            throw new InvalidDataException("The JPEG-LS image width is missing.");
        }

        return new(width, ResolveDimension(frame.Height, extended.Height));
    }

    /// <summary>Resolves one dimension supplied in the frame header or the LSE segment.</summary>
    /// <param name="frame">The dimension from the frame header.</param>
    /// <param name="extended">The dimension from the LSE segment, or zero.</param>
    /// <returns>The effective dimension.</returns>
    /// <exception cref="InvalidDataException">The two nonzero dimensions conflict.</exception>
    private static int ResolveDimension(int frame, int extended)
    {
        if (extended != 0 && frame != 0 && frame != extended)
        {
            throw new InvalidDataException("The JPEG-LS extended dimensions conflict with the frame header.");
        }

        return extended == 0 ? frame : extended;
    }

    /// <summary>Locates height metadata specified directly after the first scan.</summary>
    /// <param name="sizing">A copy of the marker reader at the first scan header.</param>
    /// <param name="size">The verified width and unresolved height.</param>
    /// <param name="headers">The initial frame metadata.</param>
    /// <param name="cancellationToken">Cancels inspection of the coded scan.</param>
    /// <returns>The frame metadata with the resolved height.</returns>
    /// <exception cref="InvalidDataException">The height was not specified as required.</exception>
    private static JpegLsHeaders ReadDelayedHeight(
        JpegLsMarkers sizing,
        ImageSize size,
        in JpegLsHeaders headers,
        CancellationToken cancellationToken)
    {
        _ = sizing.ReadSegment();
        var marker = sizing.SkipCodedScan(cancellationToken);
        var payload = sizing.ReadSegment();
        var resolved = marker switch
        {
            JpegLsMarkers.DefineHeight => DefineHeight(size.Width, payload),
            JpegLsMarkers.Preset when !payload.IsEmpty && payload[0] == Oversize => ResolveSize(size, ReadExtendedSize(payload)),
            _ => throw new InvalidDataException("The JPEG-LS image height is missing after the first scan."),
        };
        if (resolved.Height == 0)
        {
            throw new InvalidDataException("The JPEG-LS image height is zero.");
        }

        return headers with { Frame = headers.Frame with { Size = resolved }, DelayedSizeMarker = marker };
    }

    /// <summary>Reads a width-preserving height from a DNL marker.</summary>
    /// <param name="width">The previously defined width.</param>
    /// <param name="payload">The DNL segment payload.</param>
    /// <returns>The image dimensions.</returns>
    /// <exception cref="InvalidDataException">The height exceeds the buffer's dimension type.</exception>
    private static ImageSize DefineHeight(int width, ReadOnlySpan<byte> payload)
    {
        var height = ReadVariableInteger(payload);
        return height <= int.MaxValue
            ? new(width, (int)height)
            : throw new InvalidDataException("The JPEG-LS image height exceeds the supported dimension range.");
    }

    /// <summary>Reads and reconstructs scans until EOI.</summary>
    /// <param name="markers">The reader directly after SOS.</param>
    /// <param name="destination">The caller-owned output buffer.</param>
    /// <param name="headers">The frame metadata and initial coding parameters.</param>
    /// <param name="cancellationToken">Cancels parsing and reconstruction.</param>
    /// <returns>The mask of channels written.</returns>
    /// <exception cref="InvalidDataException">A component occurs in more than one scan.</exception>
    private static int DecodeScans(
        scoped ref JpegLsMarkers markers,
        Span<byte> destination,
        JpegLsHeaders headers,
        CancellationToken cancellationToken)
    {
        var seen = 0;
        var marker = JpegLsMarkers.Scan;
        while (marker != JpegLsMarkers.EndOfImage)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (marker == JpegLsMarkers.Scan)
            {
                var scan = JpegLsScan.Read(markers.ReadSegment(), headers.Frame, headers.Preset, headers.RestartInterval);
                if ((seen & scan.Channels.Mask) != 0)
                {
                    throw new InvalidDataException("A JPEG-LS component occurs in more than one scan.");
                }

                var entropy = new JpegLsEntropy(markers.Remaining);
                JpegLsScanDecoder.Decode(ref entropy, destination, scan, cancellationToken);
                markers.Remaining = entropy.EndSegment();
                SkipDelayedSize(ref markers, seen, headers.DelayedSizeMarker);
                seen |= scan.Channels.Mask;
            }
            else
            {
                headers = ReadAuxiliary(ref markers, marker, headers);
            }

            marker = markers.ReadMarker();
        }

        return seen;
    }

    /// <summary>Consumes the delayed height marker validated during header parsing.</summary>
    /// <param name="markers">The reader at the marker after a decoded scan.</param>
    /// <param name="seen">The channels decoded before this scan.</param>
    /// <param name="expected">The delayed size marker, or zero if none was present.</param>
    /// <exception cref="InvalidDataException">The first scan does not end at the delayed size marker.</exception>
    private static void SkipDelayedSize(scoped ref JpegLsMarkers markers, int seen, byte expected)
    {
        if (seen != 0 || expected == 0)
        {
            return;
        }

        if (markers.ReadMarker() != expected)
        {
            throw new InvalidDataException("The JPEG-LS scan did not end at the expected size marker.");
        }

        _ = markers.ReadSegment();
    }

    /// <summary>Reads a parameter marker or skips an uninterpreted application segment.</summary>
    /// <param name="markers">The marker reader, just after the marker code.</param>
    /// <param name="marker">The marker code.</param>
    /// <param name="headers">The effective frame and preset data.</param>
    /// <returns>The updated frame and preset data.</returns>
    /// <exception cref="NotSupportedException">The file uses an HP colour transform.</exception>
    /// <exception cref="InvalidDataException">The marker is not allowed in a JPEG-LS image.</exception>
    private static JpegLsHeaders ReadAuxiliary(scoped ref JpegLsMarkers markers, byte marker, in JpegLsHeaders headers)
    {
        if (marker == JpegLsMarkers.Preset)
        {
            return ReadPreset(markers.ReadSegment(), headers);
        }

        if (marker == JpegLsMarkers.RestartInterval)
        {
            return headers with { RestartInterval = ReadVariableInteger(markers.ReadSegment()) };
        }

        if (!JpegLsMarkers.IsApplication(marker))
        {
            throw new InvalidDataException("Unexpected marker in the JPEG-LS image.");
        }

        var payload = markers.ReadSegment();
        if (marker == JpegLsMarkers.Application8 && payload.StartsWith("mrfx"u8) && payload[^1] != 0)
        {
            throw new NotSupportedException("JPEG-LS HP colour transforms are not supported.");
        }

        return headers;
    }

    /// <summary>Reads an LSE parameter segment.</summary>
    /// <param name="payload">The preset payload.</param>
    /// <param name="headers">The effective frame and preset data.</param>
    /// <returns>The updated parameters.</returns>
    /// <exception cref="InvalidDataException">The LSE type is missing or extended dimensions repeat.</exception>
    /// <exception cref="NotSupportedException">The LSE type is not supported.</exception>
    private static JpegLsHeaders ReadPreset(ReadOnlySpan<byte> payload, in JpegLsHeaders headers)
    {
        if (payload.IsEmpty)
        {
            throw new InvalidDataException("The JPEG-LS LSE type is missing.");
        }

        return payload[0] switch
        {
            JpegLsPreset.CodingParameters => headers with { Preset = JpegLsPreset.Read(payload) },
            Oversize when headers.ExtendedSize.Width == 0 => headers with { ExtendedSize = ReadExtendedSize(payload) },
            Oversize => throw new InvalidDataException("The JPEG-LS extended dimensions are specified twice."),
            _ => throw new NotSupportedException("The JPEG-LS LSE segment type is not supported."),
        };
    }

    /// <summary>Reads the two dimensions from an LSE type 4 marker.</summary>
    /// <param name="payload">The preset payload.</param>
    /// <returns>The extended dimensions.</returns>
    /// <exception cref="InvalidDataException">A dimension does not fit in the output size type.</exception>
    private static ImageSize ReadExtendedSize(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < OversizeHeaderBytes || payload.Length != OversizeHeaderBytes + (payload[1] * sizeof(ushort)))
        {
            throw new InvalidDataException("The JPEG-LS extended dimension segment has an invalid length.");
        }

        var split = OversizeHeaderBytes + payload[1];
        var height = ReadVariableInteger(payload[OversizeHeaderBytes..split]);
        var width = ReadVariableInteger(payload[split..]);
        if (width == 0 || width > int.MaxValue || height > int.MaxValue)
        {
            throw new InvalidDataException("The JPEG-LS extended dimensions exceed the image dimension range.");
        }

        return new((int)width, (int)height);
    }

    /// <summary>Reads a two-, three-, or four-byte unsigned big-endian field.</summary>
    /// <param name="payload">The bytes of the field, without padding.</param>
    /// <returns>The integer value.</returns>
    /// <exception cref="InvalidDataException">The field has an invalid length.</exception>
    private static uint ReadVariableInteger(ReadOnlySpan<byte> payload)
    {
        if (payload.Length is < sizeof(ushort) or > MaximumIntegerLength)
        {
            throw new InvalidDataException("A JPEG-LS preset integer has an invalid length.");
        }

        if (payload.Length == sizeof(ushort))
        {
            return BinaryPrimitives.ReadUInt16BigEndian(payload);
        }

        uint result = 0;
        foreach (var value in payload)
        {
            result = (result << ByteBits) | value;
        }

        return result;
    }
}
