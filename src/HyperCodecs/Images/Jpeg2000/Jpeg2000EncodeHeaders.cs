// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes T.800 Annex A codestream markers and Annex I JP2 boxes.</summary>
internal static class Jpeg2000EncodeHeaders
{
    /// <summary>The length of the SOT header and SOD marker included in Psot.</summary>
    private const int TileHeaderLength = 14;

    /// <summary>The bytes occupied by a marker and its segment length.</summary>
    private const int MarkerPrefix = sizeof(ushort) + sizeof(ushort);

    /// <summary>The JP2 file type brand.</summary>
    private const uint Jp2Brand = 0x6A703220;

    /// <summary>Gets the EOC marker.</summary>
    internal static ReadOnlySpan<byte> EndMarker => [0xFF, 0xD9];

    /// <summary>Gets the default reversible LRCP coding parameters for one layer and 64-by-64 blocks.</summary>
    private static ReadOnlySpan<byte> Coding => [0xFF, 0x52, 0x00, 0x0C, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x04, 0x04, 0x00, 0x01];

    /// <summary>Gets the unit steps for LL and 32 detail groups, with two guard bits (T.800 E-2 and E-10).</summary>
    private static ReadOnlySpan<byte> Quantization =>
    [
        0x40, 0x40,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
        0x48, 0x48, 0x50, 0x48, 0x48, 0x50,
    ];

    /// <summary>Gets the JP2 file type box and the sized JP2 header box with sRGB and straight-alpha channels.</summary>
    private static ReadOnlySpan<byte> Jp2Header =>
    [
        0x00, 0x00, 0x00, 0x14, 0x66, 0x74, 0x79, 0x70, 0x6A, 0x70, 0x32, 0x20, 0x00, 0x00, 0x00, 0x00, 0x6A, 0x70, 0x32, 0x20,
        0x00, 0x00, 0x00, 0x4F, 0x6A, 0x70, 0x32, 0x68,
        0x00, 0x00, 0x00, 0x16, 0x69, 0x68, 0x64, 0x72, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x04, 0x07, 0x07, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x0F, 0x63, 0x6F, 0x6C, 0x72, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10,
        0x00, 0x00, 0x00, 0x22, 0x63, 0x64, 0x65, 0x66, 0x00, 0x04,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x01,
        0x00, 0x01, 0x00, 0x00, 0x00, 0x02,
        0x00, 0x02, 0x00, 0x00, 0x00, 0x03,
        0x00, 0x03, 0x00, 0x01, 0x00, 0x00
    ];

    /// <summary>Gets the final JP2 codestream box header, whose zero length extends to EOF.</summary>
    private static ReadOnlySpan<byte> FinalCodestreamBox => [0x00, 0x00, 0x00, 0x00, 0x6A, 0x70, 0x32, 0x63];

    /// <summary>Writes T.800 A.5.1 and A.6.1–A.6.5 for native component planes.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="size">The zero-origin reference-grid size.</param>
    /// <param name="planes">The native plane descriptors.</param>
    /// <param name="options">The validated coding options.</param>
    /// <param name="precincts">The per-resolution COD precinct fields.</param>
    /// <param name="quantization">The consecutive component quantization tables.</param>
    /// <param name="length">The length of each table, or the shared lossy table.</param>
    internal static void WritePlanarMain(
        IBufferWriter<byte> destination,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000EncodingOptions options,
        ReadOnlySpan<byte> precincts,
        ReadOnlySpan<byte> quantization,
        int length)
    {
        var capabilities = options.NonlinearTransforms.IsEmpty ? (ushort)0 : Jpeg2000NonlinearityMarker.Capability;
        WriteSize(destination, size, options.TileSize, planes.Length, planes, (ushort)(capabilities | Extensions(options)));
        WriteHighThroughput(destination, options, quantization, length);
        WriteCoding(destination, options, precincts, quantization[..length]);
        Jpeg2000ComponentRegistrationMarker.Write(destination, options.ComponentRegistrations.Span);
        if (options.QuantizationStep != 0)
        {
            return;
        }

        var defaultTable = quantization[..length];
        var indexBytes = Jpeg2000ComponentTables.IndexBytes(planes.Length);
        for (var component = 1; component < planes.Length; component++)
        {
            var table = quantization.Slice(component * length, length);
            if (!table.SequenceEqual(defaultTable))
            {
                WriteComponentQuantization(destination, component, indexBytes, table);
            }
        }
    }

    /// <summary>Writes the JP2 signature, file type, image header and final codestream box prefix.</summary>
    /// <param name="destination">The standalone JP2 writer.</param>
    /// <param name="size">The image dimensions.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteJp2(IBufferWriter<byte> destination, ImageSize size) => WriteJp2(destination, size, Jp2Brand);

    /// <summary>Writes SOC, SIZ, COD and QCD for the supported reversible profile.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="size">The full image dimensions.</param>
    /// <param name="components">The number of unsigned eight-bit components.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteMain(IBufferWriter<byte> destination, ImageSize size, int components) =>
        WriteMain(destination, size, components, 0);

    /// <summary>Writes SOC, SIZ, COD and QCD for a reversible multiresolution codestream.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="size">The full image dimensions.</param>
    /// <param name="components">The number of unsigned eight-bit components.</param>
    /// <param name="levels">The number of dyadic wavelet decompositions.</param>
    internal static void WriteMain(IBufferWriter<byte> destination, ImageSize size, int components, int levels)
    {
        WriteSize(destination, size, new(Jpeg2000Encoder.TileSide, Jpeg2000Encoder.TileSide), components, default, 0);
        WriteCoding(destination, levels);
    }

    /// <summary>Writes SOC, SIZ, COD and QCD for a configurable LRCP codestream.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="size">The full image dimensions.</param>
    /// <param name="components">The number of unsigned eight-bit components.</param>
    /// <param name="options">The validated coding settings.</param>
    /// <param name="precincts">The per-resolution COD precinct fields or an empty span.</param>
    /// <param name="quantization">The QCD payload.</param>
    internal static void WriteMain(
        IBufferWriter<byte> destination,
        ImageSize size,
        int components,
        in Jpeg2000EncodingOptions options,
        ReadOnlySpan<byte> precincts,
        ReadOnlySpan<byte> quantization)
    {
        WriteSize(destination, size, options.TileSize, components, default, Extensions(options));
        WriteHighThroughput(destination, options, quantization, quantization.Length);
        WriteCoding(destination, options, precincts, quantization);
        Jpeg2000ComponentRegistrationMarker.Write(destination, options.ComponentRegistrations.Span);
    }

    /// <summary>Writes the JPH or JP2 signature, file type, image header and final codestream box prefix.</summary>
    /// <param name="destination">The standalone file writer.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The coding settings; high throughput coding selects the JPH brand of T.814 Annex D.</param>
    internal static void WriteFile(IBufferWriter<byte> destination, ImageSize size, in Jpeg2000EncodingOptions options)
    {
        const uint JphBrand = 0x6A706820;
        WriteJp2(destination, size, options.HighThroughput ? JphBrand : Jp2Brand);
    }

    /// <summary>Selects the unit-step quantizer entries for the requested decomposition levels.</summary>
    /// <param name="levels">The number of decomposition levels.</param>
    /// <returns>The QCD payload without its marker or length.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> QuantizationFor(int levels) => Quantization[..(1 + 1 + (levels * Jpeg2000Subbands.DetailBands))];

    /// <summary>Writes the SOT/SOD pair and the first and only tile-part payload.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="index">The raster-order tile index.</param>
    /// <param name="packets">The complete serialized packets for this tile.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteTile(IBufferWriter<byte> destination, int index, ReadOnlySpan<byte> packets) =>
        WriteTile(destination, index, packets, default, default, CancellationToken.None);

    /// <summary>Writes the first tile-part with its optional nonlinear transform overrides.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="index">The raster-order tile index.</param>
    /// <param name="packets">The complete serialized packets for this tile.</param>
    /// <param name="transforms">The declared nonlinear transform payloads.</param>
    /// <param name="order">The keys for this tile's transform overrides.</param>
    /// <param name="token">Cancels writing the overrides.</param>
    internal static void WriteTile(
        IBufferWriter<byte> destination,
        int index,
        ReadOnlySpan<byte> packets,
        ReadOnlySpan<Jpeg2000NonlinearTransformSegment> transforms,
        ReadOnlySpan<ulong> order,
        CancellationToken token)
    {
        const int IndexOffset = 4;
        const int LengthOffset = IndexOffset + sizeof(ushort);
        const int StartOfTilePartLength = 10;
        const int PartCount = 11;
        const ushort StartTilePart = 0xFF90;
        const ushort StartData = 0xFF93;
        var markerBytes = Jpeg2000NonlinearEncoding.Measure(transforms, order);
        var headerLength = markerBytes == 0 ? TileHeaderLength : TileHeaderLength - sizeof(ushort);
        var header = destination.GetSpan(headerLength)[..headerLength];
        header.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(header, StartTilePart);
        BinaryPrimitives.WriteUInt16BigEndian(header[sizeof(ushort)..], StartOfTilePartLength);
        BinaryPrimitives.WriteUInt16BigEndian(header[IndexOffset..], (ushort)index);
        BinaryPrimitives.WriteUInt32BigEndian(header[LengthOffset..], TileHeaderLength + (uint)packets.Length + markerBytes);
        header[PartCount] = 1;
        if (markerBytes == 0)
        {
            BinaryPrimitives.WriteUInt16BigEndian(header[^sizeof(ushort)..], StartData);
            destination.Advance(headerLength);
        }
        else
        {
            destination.Advance(headerLength);
            Jpeg2000NonlinearEncoding.Write(destination, transforms, order, token);
            BinaryPrimitives.WriteUInt16BigEndian(destination.GetSpan(sizeof(ushort)), StartData);
            destination.Advance(sizeof(ushort));
        }

        destination.Write(packets);
    }

    /// <summary>Writes the signature, a file type box with the given brand, the image header and final codestream box prefix.</summary>
    /// <param name="destination">The standalone file writer.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="brand">The file type brand, also listed as the only compatible brand.</param>
    private static void WriteJp2(IBufferWriter<byte> destination, ImageSize size, uint brand)
    {
        const int ImageHeightOffset = 36;
        const int ImageWidthOffset = ImageHeightOffset + sizeof(uint);
        const int BrandOffset = 8;
        const int CompatibilityOffset = 16;
        destination.Write(Jpeg2000Image.Jp2Signature);
        var header = Jp2Header;
        var output = destination.GetSpan(header.Length);
        header.CopyTo(output);
        BinaryPrimitives.WriteUInt32BigEndian(output[BrandOffset..], brand);
        BinaryPrimitives.WriteUInt32BigEndian(output[CompatibilityOffset..], brand);
        BinaryPrimitives.WriteUInt32BigEndian(output[ImageHeightOffset..], (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(output[ImageWidthOffset..], (uint)size.Width);
        destination.Advance(header.Length);

        // Annex I.4 permits zero only on the final box, so no file-sized buffer is needed.
        destination.Write(FinalCodestreamBox);
    }

    /// <summary>Gets the Rsiz extension flags implied by the coding settings.</summary>
    /// <param name="options">The coding settings.</param>
    /// <returns>The flags to combine into Rsiz.</returns>
    private static ushort Extensions(in Jpeg2000EncodingOptions options) => options.HighThroughput ? Jpeg2000HighThroughputEncodeCapabilities.Extended : (ushort)0;

    /// <summary>Writes CAP when the codestream uses high throughput block coding.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="options">The coding settings.</param>
    /// <param name="quantization">The consecutive quantizer payloads.</param>
    /// <param name="length">The length of each payload.</param>
    private static void WriteHighThroughput(IBufferWriter<byte> destination, in Jpeg2000EncodingOptions options, ReadOnlySpan<byte> quantization, int length)
    {
        if (options.HighThroughput)
        {
            Jpeg2000HighThroughputEncodeCapabilities.Write(destination, quantization, length, options.QuantizationStep != 0);
        }
    }

    /// <summary>Writes the reference grid and repeated component descriptors.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="size">The full image dimensions.</param>
    /// <param name="tile">The nominal tile dimensions.</param>
    /// <param name="components">The number of eight-bit components.</param>
    /// <param name="planes">The native descriptors, or empty for packed RGBA8 input.</param>
    /// <param name="capabilities">The extension flags in Rsiz.</param>
    private static void WriteSize(IBufferWriter<byte> destination, ImageSize size, ImageSize tile, int components, ReadOnlySpan<Jpeg2000ComponentPlane> planes, ushort capabilities)
    {
        const int FixedSize = 42;
        const int ComponentFieldBytes = 3;
        const int ComponentCount = FixedSize - sizeof(ushort);
        const int CapabilityOffset = sizeof(uint) + sizeof(ushort);
        const int WidthOffset = 8;
        const int HeightOffset = 12;
        const int TileWidthOffset = 24;
        const int TileHeightOffset = 28;
        var length = FixedSize + (components * ComponentFieldBytes);
        var header = destination.GetSpan(length)[..length];
        header.Clear();
        Jpeg2000Image.CodestreamSignature.CopyTo(header);
        BinaryPrimitives.WriteUInt16BigEndian(header[sizeof(uint)..], (ushort)(length - sizeof(uint)));
        BinaryPrimitives.WriteUInt16BigEndian(header[CapabilityOffset..], capabilities);
        BinaryPrimitives.WriteUInt32BigEndian(header[WidthOffset..], (uint)size.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[HeightOffset..], (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(header[TileWidthOffset..], (uint)tile.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[TileHeightOffset..], (uint)tile.Height);
        BinaryPrimitives.WriteUInt16BigEndian(header[ComponentCount..], (ushort)components);
        if (planes.IsEmpty)
        {
            WriteComponentFields(header[FixedSize..]);
        }
        else
        {
            WriteNativeComponentFields(header[FixedSize..], planes);
        }

        destination.Advance(length);
    }

    /// <summary>Writes each component's native precision and sampling spacing (T.800 Table A.10).</summary>
    /// <param name="destination">The SIZ component descriptor bytes.</param>
    /// <param name="planes">The native plane descriptors.</param>
    private static void WriteNativeComponentFields(Span<byte> destination, ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        const int FieldLength = 3;
        foreach (ref readonly var plane in planes)
        {
            destination[0] = plane.Precision.Descriptor;
            destination[1] = (byte)plane.HorizontalSampling;
            destination[FieldLength - 1] = (byte)plane.VerticalSampling;
            destination = destination[FieldLength..];
        }
    }

    /// <summary>Writes a component-specific QCC entry (T.800 A.6.5).</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="component">The zero-based component index.</param>
    /// <param name="indexBytes">The index width for the SIZ component count.</param>
    /// <param name="quantization">The component's reversible quantizer table.</param>
    private static void WriteComponentQuantization(IBufferWriter<byte> destination, int component, int indexBytes, ReadOnlySpan<byte> quantization)
    {
        const ushort QuantizationComponentMarker = 0xFF5D;
        var size = MarkerPrefix + indexBytes + quantization.Length;
        var target = destination.GetSpan(size);
        BinaryPrimitives.WriteUInt16BigEndian(target, QuantizationComponentMarker);
        BinaryPrimitives.WriteUInt16BigEndian(target[sizeof(ushort)..], (ushort)(size - sizeof(ushort)));
        if (indexBytes == 1)
        {
            target[MarkerPrefix] = (byte)component;
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(target[MarkerPrefix..], (ushort)component);
        }

        quantization.CopyTo(target[(MarkerPrefix + indexBytes)..]);
        destination.Advance(size);
    }

    /// <summary>Writes the shared COD and QCD markers.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="options">The validated coding options.</param>
    /// <param name="precincts">The explicit COD precinct bytes.</param>
    /// <param name="quantization">The default quantizer table.</param>
    private static void WriteCoding(
        IBufferWriter<byte> destination,
        in Jpeg2000EncodingOptions options,
        ReadOnlySpan<byte> precincts,
        ReadOnlySpan<byte> quantization)
    {
        const int StyleOffset = 4;
        const int OrderOffset = 5;
        const int LayersOffset = 6;
        const int TransformOffset = 8;
        const int LevelsOffset = 9;
        const int WidthOffset = 10;
        const int HeightOffset = 11;
        const int BlockStyleOffset = 12;
        const int WaveletOffset = 13;
        var length = Coding.Length + precincts.Length;
        var bytes = destination.GetSpan(length)[..length];
        Coding.CopyTo(bytes);
        BinaryPrimitives.WriteUInt16BigEndian(bytes[sizeof(ushort)..], (ushort)(length - sizeof(ushort)));
        bytes[StyleOffset] = (byte)((byte)options.PacketMarkers | (precincts.IsEmpty ? 0 : 1));
        bytes[OrderOffset] = (byte)options.Progression;
        BinaryPrimitives.WriteUInt16BigEndian(bytes[LayersOffset..], options.QualityLayers);
        bytes[TransformOffset] = options.ColorTransform ? (byte)1 : (byte)0;
        bytes[LevelsOffset] = (byte)options.DecompositionLevels;
        var block = options.EffectiveBlockSize;
        bytes[WidthOffset] = (byte)(BitOperations.Log2((uint)block.Width) - Jpeg2000Header.MinimumBlockExponent);
        bytes[HeightOffset] = (byte)(BitOperations.Log2((uint)block.Height) - Jpeg2000Header.MinimumBlockExponent);
        bytes[BlockStyleOffset] = (byte)options.EffectiveBlockStyle;
        bytes[WaveletOffset] = options.QuantizationStep == 0 ? (byte)1 : (byte)0;
        precincts.CopyTo(bytes[Coding.Length..]);
        destination.Advance(length);
        var quantizationDefault = destination.GetSpan(MarkerPrefix + quantization.Length);
        WriteQuantization(quantizationDefault, quantization);
        destination.Advance(MarkerPrefix + quantization.Length);
    }

    /// <summary>Writes the LRCP coding parameters and one reversible step per band.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="levels">The number of decomposition levels.</param>
    private static void WriteCoding(IBufferWriter<byte> destination, int levels)
    {
        const int LevelsOffset = 9;
        var quantization = QuantizationFor(levels);
        var mainLength = Coding.Length + MarkerPrefix + quantization.Length;
        var bytes = destination.GetSpan(mainLength);
        Coding.CopyTo(bytes);
        bytes[LevelsOffset] = (byte)levels;
        WriteQuantization(bytes[Coding.Length..], quantization);
        destination.Advance(mainLength);
    }

    /// <summary>Writes the QCD marker and its resolved quantizer payload.</summary>
    /// <param name="target">Space for the complete marker.</param>
    /// <param name="quantization">The encoded step sizes.</param>
    private static void WriteQuantization(Span<byte> target, ReadOnlySpan<byte> quantization)
    {
        const ushort QuantizationMarker = 0xFF5C;
        BinaryPrimitives.WriteUInt16BigEndian(target, QuantizationMarker);
        BinaryPrimitives.WriteUInt16BigEndian(target[sizeof(ushort)..], (ushort)(quantization.Length + sizeof(ushort)));
        quantization.CopyTo(target[MarkerPrefix..]);
    }

    /// <summary>Writes eight unsigned bits and unit sampling for each SIZ component.</summary>
    /// <param name="destination">The repeated component fields.</param>
    private static void WriteComponentFields(Span<byte> destination)
    {
        ReadOnlySpan<byte> descriptor = [0x07, 0x01, 0x01];
        for (var offset = 0; offset < destination.Length; offset += descriptor.Length)
        {
            descriptor.CopyTo(destination[offset..]);
        }
    }
}
