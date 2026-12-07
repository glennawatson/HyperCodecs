// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Mjpeg;

/// <summary>Locates a source field's tables, headers and entropy data within a standalone JPEG.</summary>
/// <param name="Size">The visible dimensions of the source field.</param>
/// <param name="QuantisationAt">The first DQT marker offset.</param>
/// <param name="QuantisationBytes">The total bytes of all DQT definition payloads.</param>
/// <param name="HuffmanAt">The first DHT marker offset.</param>
/// <param name="HuffmanBytes">The total bytes of all DHT definition payloads.</param>
/// <param name="Frame">The SOF length word and payload.</param>
/// <param name="Scan">The SOS length word and payload.</param>
/// <param name="Entropy">The bytes of the scan before its EOI marker.</param>
/// <param name="StuffingBytes">The count of stuffed zeroes after FF entropy bytes.</param>
internal readonly record struct MotionJpegSourceField(
    ImageSize Size,
    int QuantisationAt,
    int QuantisationBytes,
    int HuffmanAt,
    int HuffmanBytes,
    Range Frame,
    Range Scan,
    Range Entropy,
    int StuffingBytes);
