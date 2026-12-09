// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Frames independently specified Annex J marker payloads around otherwise unchanged packets.</summary>
internal static class Jpeg2000DecorrelationInput
{
    /// <summary>Gets a two-to-three transform with permuted input and output component lists.</summary>
    internal static ReadOnlySpan<byte> RectangularCollection => [0x00, 0x01, 0x01, 0x00, 0x02, 0x01, 0x00, 0x00, 0x03, 0x02, 0x00, 0x01, 0x00, 0x02, 0x01];

    /// <summary>Gets a singleton identity collection whose outputs use offset array two.</summary>
    internal static ReadOnlySpan<byte> IdentityCollection => [0x00, 0x01, 0x01, 0x00, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x02, 0x00];

    /// <summary>Gets a three-to-three transform in component order using matrix array one and offset array two.</summary>
    internal static ReadOnlySpan<byte> SquareCollection => [0x00, 0x01, 0x01, 0x00, 0x03, 0x00, 0x01, 0x02, 0x00, 0x03, 0x00, 0x01, 0x02, 0x00, 0x02, 0x01];

    /// <summary>Serializes one unfragmented MCT payload of binary64 elements.</summary>
    /// <param name="kind">The array kind: one for a matrix or two for offsets.</param>
    /// <param name="index">The array index.</param>
    /// <param name="values">The elements in row order.</param>
    /// <returns>The marker payload.</returns>
    internal static byte[] WriteDoubleArray(byte kind, byte index, ReadOnlySpan<double> values)
    {
        const int Prefix = sizeof(ushort) * 3;
        const byte DoubleFormat = 0x0C;
        var payload = new byte[Prefix + (values.Length * sizeof(double))];
        payload[sizeof(ushort)] = (byte)(DoubleFormat | kind);
        payload[sizeof(ushort) + 1] = index;
        for (var element = 0; element < values.Length; element++)
        {
            BinaryPrimitives.WriteDoubleBigEndian(payload.AsSpan(Prefix + (element * sizeof(double))), values[element]);
        }

        return payload;
    }

    /// <summary>Wraps a Part 1 codestream in the advertised array decorrelation extension.</summary>
    /// <param name="raw">The original codestream containing the native coded components.</param>
    /// <param name="markers">The complete transform markers to insert after SIZ.</param>
    /// <param name="nonlinear">Whether to also advertise reverse point transforms.</param>
    /// <returns>The raw Part 2 codestream.</returns>
    internal static byte[] AddMain(ReadOnlySpan<byte> raw, ReadOnlySpan<byte> markers, bool nonlinear)
    {
        const int LengthOffset = sizeof(ushort) * 2;
        const ushort ArrayCapability = 0x8100;
        const ushort NonlinearCapability = 0x0200;
        const byte ArrayTransform = 2;
        const int TransformField = sizeof(ushort) * 2;
        const ushort CodingMarker = 0xFF52;
        var sizeEnd = LengthOffset + BinaryPrimitives.ReadUInt16BigEndian(raw[LengthOffset..]);
        var output = new byte[raw.Length + markers.Length];
        raw[..sizeEnd].CopyTo(output);
        markers.CopyTo(output.AsSpan(sizeEnd));
        raw[sizeEnd..].CopyTo(output.AsSpan(sizeEnd + markers.Length));
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(LengthOffset + sizeof(ushort)), nonlinear ? (ushort)(ArrayCapability | NonlinearCapability) : ArrayCapability);
        var coding = Find(output, sizeEnd + markers.Length, CodingMarker);
        output[coding + LengthOffset + TransformField] = ArrayTransform;
        return output;
    }

    /// <summary>Inserts test markers in the first tile-part, updating its byte count.</summary>
    /// <param name="raw">The codestream with the capability already signalled.</param>
    /// <param name="markers">The complete tile-header marker bytes.</param>
    /// <param name="index">The raster-order tile index.</param>
    /// <returns>The complete codestream with its tile override.</returns>
    internal static byte[] AddTile(ReadOnlySpan<byte> raw, ReadOnlySpan<byte> markers, int index)
    {
        const ushort StartTile = 0xFF90;
        const int SizeLength = sizeof(ushort) * 2;
        const int TileLength = sizeof(ushort) * 3;
        const int TileHeader = sizeof(ushort) * 6;
        var cursor = Find(raw, SizeLength + BinaryPrimitives.ReadUInt16BigEndian(raw[SizeLength..]), StartTile);
        for (var tile = 0; tile < index; tile++)
        {
            cursor += (int)BinaryPrimitives.ReadUInt32BigEndian(raw[(cursor + TileLength)..]);
        }

        var split = cursor + TileHeader;
        var output = new byte[raw.Length + markers.Length];
        raw[..split].CopyTo(output);
        markers.CopyTo(output.AsSpan(split));
        raw[split..].CopyTo(output.AsSpan(split + markers.Length));
        var length = BinaryPrimitives.ReadUInt32BigEndian(output.AsSpan(cursor + TileLength));
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(cursor + TileLength), length + (uint)markers.Length);
        return output;
    }

    /// <summary>Serializes a one-stage array decorrelation collection framed as a single MCC segment.</summary>
    /// <param name="inputs">The coded components that feed the matrix.</param>
    /// <param name="outputs">The reconstructed components in matrix row order.</param>
    /// <param name="matrix">The matrix array index, or zero for an identity.</param>
    /// <param name="offset">The offset array index, or zero for none.</param>
    /// <param name="forceWide">Whether to use two-byte indices even when every index fits one byte.</param>
    /// <returns>The MCC payload.</returns>
    internal static byte[] CollectionPayload(int[] inputs, int[] outputs, byte matrix, byte offset, bool forceWide = false)
    {
        const byte ArrayDecorrelation = 1;
        const int WideFlag = 0x8000;
        var body = new List<byte> { 0, 1, ArrayDecorrelation };
        foreach (var list in new[] { inputs, outputs })
        {
            var wide = forceWide || Array.Exists(list, static index => index > byte.MaxValue);
            var count = list.Length | (wide ? WideFlag : 0);
            body.Add((byte)(count >> 8));
            body.Add((byte)count);
            foreach (var index in list)
            {
                if (wide)
                {
                    body.Add((byte)(index >> 8));
                }

                body.Add((byte)index);
            }
        }

        body.AddRange([0, offset, matrix]);
        return [0, 0, 0, 0, 0, .. body];
    }

    /// <summary>Changes the multiple component transform byte in the main COD marker.</summary>
    /// <param name="stream">The codestream to modify in place.</param>
    /// <param name="value">The new transform value.</param>
    internal static void SetTransform(byte[] stream, byte value)
    {
        const int TransformFromMarker = (sizeof(ushort) * 2) + 4;
        var coding = stream.AsSpan().IndexOf<byte>([0xFF, 0x52]);
        stream[coding + TransformFromMarker] = value;
    }

    /// <summary>Writes one complete marker segment.</summary>
    /// <param name="writer">The marker destination.</param>
    /// <param name="marker">The wire marker code.</param>
    /// <param name="body">The payload without its length.</param>
    internal static void Write(IBufferWriter<byte> writer, ushort marker, ReadOnlySpan<byte> body)
    {
        const int Prefix = sizeof(ushort) * 2;
        var bytes = writer.GetSpan(Prefix + body.Length);
        BinaryPrimitives.WriteUInt16BigEndian(bytes, marker);
        BinaryPrimitives.WriteUInt16BigEndian(bytes[sizeof(ushort)..], (ushort)(sizeof(ushort) + body.Length));
        body.CopyTo(bytes[Prefix..]);
        writer.Advance(Prefix + body.Length);
    }

    /// <summary>Writes only the common precision marker.</summary>
    /// <param name="writer">The marker destination.</param>
    /// <param name="components">The reconstructed component count.</param>
    /// <param name="descriptor">The shared precision descriptor.</param>
    internal static void WriteImageDepthOnly(IBufferWriter<byte> writer, byte components, byte descriptor) => Write(writer, 0xFF78, [0x80, components, descriptor]);

    /// <summary>Writes the common precision and a single transform stage for all tiles.</summary>
    /// <param name="writer">The marker destination.</param>
    /// <param name="components">The reconstructed component count.</param>
    /// <param name="descriptor">The shared precision descriptor.</param>
    internal static void WriteImageDepth(IBufferWriter<byte> writer, byte components, byte descriptor)
    {
        const ushort Depth = 0xFF78;
        const ushort Order = 0xFF77;
        Write(writer, Depth, [0x80, components, descriptor]);
        Write(writer, Order, [1, 0]);
    }

    /// <summary>Builds a packet stream for signed 8-bit coded samples, independently of the Annex J path.</summary>
    /// <param name="samples">The centred samples in planar order.</param>
    /// <param name="size">The source dimensions.</param>
    /// <param name="tile">The tile dimensions.</param>
    /// <param name="count">The number of coded components.</param>
    /// <param name="token">Cancels encoding the independent planes.</param>
    /// <returns>The original codestream.</returns>
    internal static byte[] EncodeSigned(ReadOnlySpan<int> samples, ImageSize size, ImageSize tile, int count, CancellationToken token) =>
        EncodeSigned(samples, size, count, Jpeg2000EncodingOptions.Default with { TileSize = tile }, token);

    /// <summary>Builds a packet stream for signed 8-bit coded samples with the given coding options.</summary>
    /// <param name="samples">The centred samples in planar order.</param>
    /// <param name="size">The source dimensions.</param>
    /// <param name="count">The number of coded components.</param>
    /// <param name="options">The wavelet, tiling and quantization options.</param>
    /// <param name="token">Cancels encoding the independent planes.</param>
    /// <returns>The original codestream.</returns>
    internal static byte[] EncodeSigned(ReadOnlySpan<int> samples, ImageSize size, int count, in Jpeg2000EncodingOptions options, CancellationToken token)
    {
        var planes = new Jpeg2000ComponentPlane[count];
        var area = size.Width * size.Height;
        for (var component = 0; component < count; component++)
        {
            planes[component] = new(size, component * area, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true));
        }

        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, encoded, token);
        return encoded.WrittenSpan.ToArray();
    }

    /// <summary>Finds a test fixture's marker by skipping its preceding length-delimited segments.</summary>
    /// <param name="source">The fixture codestream.</param>
    /// <param name="cursor">The offset of the first candidate marker.</param>
    /// <param name="marker">The expected marker.</param>
    /// <returns>The offset of that marker.</returns>
    private static int Find(ReadOnlySpan<byte> source, int cursor, ushort marker)
    {
        while (BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]) != marker)
        {
            cursor += sizeof(ushort);
            cursor += BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]);
        }

        return cursor;
    }
}
