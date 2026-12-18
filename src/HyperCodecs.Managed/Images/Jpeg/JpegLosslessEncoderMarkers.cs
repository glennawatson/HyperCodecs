// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes the SOF3 and lossless SOS markers from T.81 B.2.2 and B.2.3.</summary>
internal static class JpegLosslessEncoderMarkers
{
    /// <summary>The interleaved prediction selection for left plus above minus upper left.</summary>
    private const byte GradientPredictor = 4;

    /// <summary>The packed horizontal and vertical sampling factors, each equal to one.</summary>
    private const byte FullSampling = 0x11;

    /// <summary>The length of the SOF3 dimensions, precision, and component count.</summary>
    private const int FramePrefix = 6;

    /// <summary>The offset of the width in the frame payload.</summary>
    private const int WidthOffset = 1 + sizeof(ushort);

    /// <summary>The size of the predictor, zero spectral limit and zero point transform.</summary>
    private const int ScanSuffix = 3;

    /// <summary>The maximum frame payload length in this encoder profile.</summary>
    private const int FrameWorkspace = FramePrefix + (JpegLosslessEncoding.MaximumComponents * JpegHeader.ComponentBytes);

    /// <summary>The maximum scan header payload length in this encoder profile.</summary>
    private const int ScanWorkspace = 1 + (JpegLosslessEncoding.MaximumComponents * JpegLosslessScan.SelectorBytes) + ScanSuffix;

    /// <summary>Gets the identifiers for a raw raster with no RGB colour assignment.</summary>
    private static ReadOnlySpan<byte> RawIdentifiers => [0x01, 0x02, 0x03, 0x04];

    /// <summary>Writes the lossless frame, its one Huffman table and the interleaved scan header.</summary>
    /// <param name="destination">The destination at the start of the image.</param>
    /// <param name="encoding">The validated frame layout and sample depth.</param>
    internal static void Write(IBufferWriter<byte> destination, JpegLosslessEncoding encoding)
    {
        ReadOnlySpan<byte> signature = [byte.MaxValue, (byte)JpegMarker.StartOfImage];
        destination.Write(signature);
        var definition = JpegLosslessEncoderDifferences.Definition;
        JpegEncoderMarkers.WriteSegmentPrefix(destination, JpegMarker.DefineHuffmanTable, definition.Length);
        destination.Write(definition);

        // RGB sample values are preserved directly, so this is not labelled as a YCbCr JFIF stream.
        var identifiers = encoding.Components == JpegLosslessEncoding.RedGreenBlueComponents ? "RGB"u8 : RawIdentifiers[..encoding.Components];
        WriteFrame(destination, encoding, identifiers);
        WriteScan(destination, identifiers);
    }

    /// <summary>Writes the frame with no quantisation and full sampling for every component.</summary>
    /// <param name="destination">The marker output.</param>
    /// <param name="encoding">The validated frame layout and sample depth.</param>
    /// <param name="identifiers">The component IDs in frame order.</param>
    private static void WriteFrame(IBufferWriter<byte> destination, JpegLosslessEncoding encoding, ReadOnlySpan<byte> identifiers)
    {
        Span<byte> workspace = stackalloc byte[FrameWorkspace];
        var frame = workspace[..(FramePrefix + (identifiers.Length * JpegHeader.ComponentBytes))];
        frame[0] = (byte)encoding.Precision;
        BinaryPrimitives.WriteUInt16BigEndian(frame[1..], (ushort)encoding.Size.Height);
        BinaryPrimitives.WriteUInt16BigEndian(frame[WidthOffset..], (ushort)encoding.Size.Width);
        frame[FramePrefix - 1] = (byte)identifiers.Length;
        for (var component = 0; component < identifiers.Length; component++)
        {
            var index = FramePrefix + (component * JpegHeader.ComponentBytes);
            frame[index] = identifiers[component];
            frame[index + 1] = FullSampling;
            frame[index + JpegHeader.ComponentBytes - 1] = 0;
        }

        JpegEncoderMarkers.WriteSegmentPrefix(destination, JpegMarker.StartOfFrame3, frame.Length);
        destination.Write(frame);
    }

    /// <summary>Writes the shared average table selector, gradient predictor and zero point transform.</summary>
    /// <param name="destination">The marker output.</param>
    /// <param name="identifiers">The components in frame order.</param>
    private static void WriteScan(IBufferWriter<byte> destination, ReadOnlySpan<byte> identifiers)
    {
        Span<byte> workspace = stackalloc byte[ScanWorkspace];
        var scan = workspace[..(1 + (identifiers.Length * JpegLosslessScan.SelectorBytes) + ScanSuffix)];
        scan.Clear();
        scan[0] = (byte)identifiers.Length;
        for (var component = 0; component < identifiers.Length; component++)
        {
            scan[1 + (component * JpegLosslessScan.SelectorBytes)] = identifiers[component];
        }

        scan[^ScanSuffix] = GradientPredictor;
        JpegEncoderMarkers.WriteSegmentPrefix(destination, JpegMarker.StartOfScan, scan.Length);
        destination.Write(scan);
    }
}
