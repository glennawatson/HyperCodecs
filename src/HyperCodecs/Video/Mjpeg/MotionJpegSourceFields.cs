// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Mjpeg;

/// <summary>Validates and indexes marker segments in a source JPEG field.</summary>
internal static class MotionJpegSourceFields
{
    /// <summary>Locates the tables and single scan of a standalone baseline JPEG.</summary>
    /// <param name="source">The encoded JPEG picture or field.</param>
    /// <param name="markerless">Whether restart markers must be absent.</param>
    /// <param name="token">Cancels marker scanning.</param>
    /// <returns>The offsets and lengths needed to write the QuickTime packet.</returns>
    /// <exception cref="InvalidDataException">Required fields are missing, unexpected or out of bounds.</exception>
    /// <exception cref="NotSupportedException">The source is not a one-scan baseline JPEG with a suitable colour space.</exception>
    internal static MotionJpegSourceField Read(ReadOnlySpan<byte> source, bool markerless, CancellationToken token)
    {
        var header = JpegHeader.Read(source, sizeOnly: false, token);
        if (header.Process != JpegMarker.StartOfFrame0 || header.Color is not (JpegColor.Gray or JpegColor.LumaChroma))
        {
            throw new NotSupportedException("QuickTime Motion JPEG writing requires baseline grayscale or YCbCr JPEG input.");
        }

        var quantisation = default(TableLocation);
        var huffman = default(TableLocation);
        Range frame = default;
        var remaining = source[sizeof(ushort)..];

        // JpegHeader.Read has already walked these segments up to the scan, so the loop always ends at the scan marker.
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var marker = JpegHeader.ReadMarker(ref remaining);
            var segmentStart = source.Length - remaining.Length;
            var payload = JpegHeader.ReadSegment(ref remaining);
            var segmentEnd = source.Length - remaining.Length;
            switch (marker)
            {
                case JpegMarker.DefineQuantisationTable:
                {
                    quantisation = quantisation.Add(segmentStart, payload.Length);
                    break;
                }

                case JpegMarker.DefineHuffmanTable:
                {
                    huffman = huffman.Add(segmentStart, payload.Length);
                    break;
                }

                case JpegMarker.StartOfFrame0:
                {
                    frame = segmentStart..segmentEnd;
                    break;
                }

                case JpegMarker.StartOfScan:
                {
                    var scan = segmentStart..segmentEnd;
                    ValidateTables(quantisation, huffman, payload, header.Components);
                    var entropyEnd = FindEntropyEnd(remaining, markerless, token, out var stuffing);
                    return new(header.Size, quantisation.First, quantisation.Length, huffman.First, huffman.Length, frame, scan, segmentEnd..(segmentEnd + entropyEnd), stuffing);
                }

                default:
                {
                    break;
                }
            }
        }
    }

    /// <summary>Checks the table and scan layout before writing the container.</summary>
    /// <param name="quantisation">The quantisation marker sections.</param>
    /// <param name="huffman">The Huffman marker sections.</param>
    /// <param name="scan">The JPEG scan header payload.</param>
    /// <param name="components">The JPEG frame's component count.</param>
    /// <exception cref="InvalidDataException">The frame does not fit a single complete scan.</exception>
    private static void ValidateTables(TableLocation quantisation, TableLocation huffman, ReadOnlySpan<byte> scan, int components)
    {
        const int MaximumPayload = ushort.MaxValue - sizeof(ushort);
        _ = JpegDiscreteCosineTransformSpectral.Read(scan, components, progressive: false);
        if (scan[0] != components || quantisation.Length is <= 0 or > MaximumPayload || huffman.Length is <= 0 or > MaximumPayload)
        {
            throw new InvalidDataException("Motion JPEG needs one complete scan with its own quantisation and Huffman tables.");
        }
    }

    /// <summary>Finds a scan's EOI and counts zero bytes that must be omitted from Motion JPEG B.</summary>
    /// <param name="source">The entropy bytes ending in an EOI marker.</param>
    /// <param name="markerless">Whether restart markers are disallowed.</param>
    /// <param name="token">Cancels validation of scan framing.</param>
    /// <param name="stuffing">Receives the number of zeroes used to escape an FF entropy byte.</param>
    /// <returns>The position of the EOI prefix.</returns>
    /// <exception cref="InvalidDataException">The scan has invalid framing or unexpected markers.</exception>
    private static int FindEntropyEnd(ReadOnlySpan<byte> source, bool markerless, CancellationToken token, out int stuffing)
    {
        var offset = 0;
        stuffing = 0;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var prefix = source.IndexOf(byte.MaxValue);
            if (prefix < 0)
            {
                break;
            }

            var markerStart = source[prefix..];
            if (markerStart is [byte.MaxValue, 0, ..])
            {
                stuffing++;
                var bytes = prefix + sizeof(ushort);
                offset += bytes;
                source = source[bytes..];
                continue;
            }

            var marker = JpegHeader.ReadMarker(ref markerStart);
            if (marker == JpegMarker.EndOfImage && markerStart.IsEmpty && offset + prefix != 0)
            {
                return offset + prefix;
            }

            if (markerless || marker is < JpegMarker.DefineRestart0 or > JpegMarker.DefineRestart7)
            {
                throw new InvalidDataException("Unexpected marker in the source Motion JPEG scan.");
            }

            offset += source.Length - markerStart.Length;
            source = markerStart;
        }

        throw new InvalidDataException("The source JPEG is missing its EOI marker.");
    }

    /// <summary>Tracks the first marker and total payload size of one kind of table.</summary>
    /// <param name="First">The offset of the first segment's length word.</param>
    /// <param name="Length">The total payload bytes.</param>
    private readonly record struct TableLocation(int First, int Length)
    {
        /// <summary>Includes the payload of another table marker.</summary>
        /// <param name="position">The offset of its length word.</param>
        /// <param name="length">The payload size.</param>
        /// <returns>The location and combined size.</returns>
        internal TableLocation Add(int position, int length) => new(First == 0 ? position : First, Length + length);
    }
}
