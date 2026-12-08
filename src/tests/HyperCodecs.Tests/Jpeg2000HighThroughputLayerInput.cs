// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Produces synthetic two-sample high throughput codestreams with controlled pass boundaries.</summary>
internal static class Jpeg2000HighThroughputLayerInput
{
    /// <summary>The width of the grayscale tile and block.</summary>
    internal const int Width = 2;

    /// <summary>Writes consecutive packets with independently supplied Annex B lengths.</summary>
    /// <param name="layers">The synthetic code-block contributions in packet order.</param>
    /// <param name="planes">The significant depth written into the first packet.</param>
    /// <param name="multiple">Whether to advertise multiple high throughput sets.</param>
    /// <returns>The complete codestream.</returns>
    internal static byte[] CreateLayered(ReadOnlySpan<Jpeg2000HighThroughputLayerInputLayer> layers, int planes, bool multiple)
    {
        const int HeaderSpace = 16;
        const int QuantizedPlanes = 9;
        var packets = new ArrayBufferWriter<byte>();
        for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
        {
            var writer = new Jpeg2000EncodePacketHeaderWriter(packets.GetSpan(HeaderSpace));
            writer.Write(1, 1); // Packet present.
            writer.Write(1, 1); // The only block is included.
            if (layerIndex == 0)
            {
                writer.Write(1, QuantizedPlanes - planes + 1);
            }

            var segments = layers[layerIndex].Segments;
            Jpeg2000EncodePacket.WritePassCount(ref writer, segments.Sum(static segment => segment.Passes));
            writer.Write(0, 1);
            foreach (var segment in segments)
            {
                writer.Write(segment.Bytes.Length, Jpeg2000Packet.InitialLengthBits + BitOperations.Log2((uint)segment.Passes));
            }

            packets.Advance(writer.Finish());
            foreach (var segment in segments)
            {
                packets.Write(segment.Bytes);
            }
        }

        return CreateCodestream(packets.WrittenSpan, layers.Length, multiple);
    }

    /// <summary>Wraps known packet bytes in a single-tile grey high throughput codestream.</summary>
    /// <param name="packets">One packet per quality layer.</param>
    /// <param name="layers">The quality layer count declared in COD.</param>
    /// <param name="multiple">Whether the codestream advertises multiple high throughput sets.</param>
    /// <returns>The complete codestream.</returns>
    internal static byte[] CreateCodestream(ReadOnlySpan<byte> packets, int layers, bool multiple)
    {
        const int EndOfMarker = sizeof(uint);
        const int StyleOffset = 12;
        const int LayerOffset = 6;
        const byte Multiple = 0x20;
        var main = new ArrayBufferWriter<byte>();
        Jpeg2000EncodeHeaders.WriteMain(main, new(Width, 1), 1);
        var header = main.WrittenSpan.ToArray();
        var afterSize = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(EndOfMarker)) + EndOfMarker;
        header[EndOfMarker + sizeof(ushort)] = 0x40;
        header[afterSize + StyleOffset] = (byte)Jpeg2000HighThroughputCoding.Style;
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(afterSize + LayerOffset), (ushort)layers);
        var result = new ArrayBufferWriter<byte>();
        result.Write(header.AsSpan(0, afterSize));
        result.Write<byte>([0xFF, 0x50, 0, 0x08, 0, 0x02, 0, 0, multiple ? Multiple : (byte)0, 0]);
        result.Write(header.AsSpan(afterSize));
        Jpeg2000EncodeHeaders.WriteTile(result, 0, packets);
        result.Write(Jpeg2000EncodeHeaders.EndMarker);
        return result.WrittenSpan.ToArray();
    }
}
