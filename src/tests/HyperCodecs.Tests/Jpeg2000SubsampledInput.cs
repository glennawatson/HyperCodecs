// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds patterned or constant Part 1 planes with independent sampling and spatial packet order.</summary>
internal static class Jpeg2000SubsampledInput
{
    /// <summary>The unsigned eight-bit midpoint before level shifting.</summary>
    internal const int Midpoint = 128;

    /// <summary>The absolute image origin, deliberately odd on both axes.</summary>
    internal const uint Origin = 3;

    /// <summary>The marker, length and Scod bytes before the COD progression.</summary>
    internal const int ProgressionOffset = sizeof(uint) + 1;

    /// <summary>The two-byte layer count follows the progression byte in COD.</summary>
    internal const int TransformOffset = ProgressionOffset + 1 + sizeof(ushort);

    /// <summary>The absolute nominal tile origin.</summary>
    private const uint TileOrigin = 1;

    /// <summary>The SIZ offset of the exclusive image limits.</summary>
    private const int LimitsOffset = sizeof(ulong);

    /// <summary>The SIZ offset of the image origin.</summary>
    private const int OriginOffset = LimitsOffset + sizeof(ulong);

    /// <summary>The SIZ offset of the first tile's origin.</summary>
    private const int TileOriginOffset = OriginOffset + sizeof(ulong) + sizeof(ulong);

    /// <summary>The number of bytes before the first SIZ component.</summary>
    private const int ComponentOffset = 42;

    /// <summary>The number of bytes per SIZ component.</summary>
    private const int ComponentBytes = 3;

    /// <summary>The offset of the coding style that controls codeword termination.</summary>
    private const int CodeBlockStyleOffset = 12;

    /// <summary>Constructs a small raw test stream. Refined layers contain valid empty packets after the first layer.</summary>
    /// <param name="options">The reference-grid shape, packet order and pattern.</param>
    /// <param name="sampling">The spacing of each component.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream, with no externally stored fixture.</returns>
    internal static byte[] Build(in Jpeg2000SubsampledInputOptions options, ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling, CancellationToken token) => Build(options, sampling, null, token);

    /// <summary>Builds a patterned stream with an optional component coding and quantization override.</summary>
    /// <param name="options">The reference-grid shape, packet order and default pattern.</param>
    /// <param name="sampling">The spacing of each component.</param>
    /// <param name="componentStyle">The optional alternate component settings.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The serialized codestream.</returns>
    internal static byte[] Build(
        in Jpeg2000SubsampledInputOptions options,
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling,
        Jpeg2000SubsampledInputComponentStyle? componentStyle,
        CancellationToken token) =>
        Build(options, sampling, componentStyle, null, token);

    /// <summary>Builds a patterned image whose generated packets are reordered by explicit progression volumes.</summary>
    /// <param name="options">The reference-grid shape and default coding.</param>
    /// <param name="sampling">The spacing of each component.</param>
    /// <param name="componentStyle">The optional alternate component settings.</param>
    /// <param name="progressions">The POC volumes and placement.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The serialized codestream.</returns>
    internal static byte[] Build(
        in Jpeg2000SubsampledInputOptions options,
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling,
        Jpeg2000SubsampledInputComponentStyle? componentStyle,
        Jpeg2000SubsampledInputProgressions? progressions,
        CancellationToken token)
    {
        Span<byte> steps = stackalloc byte[Jpeg2000EncodeQuantization.MaximumLength];
        var quantization = Quantizer(steps, options);
        var alternate = componentStyle is { } style
            ? options with { Levels = style.Levels, PrecinctExponent = style.PrecinctExponent, QuantizationStep = style.QuantizationStep }
            : options;
        Span<byte> alternateSteps = stackalloc byte[Jpeg2000EncodeQuantization.MaximumLength];
        var alternateQuantization = Quantizer(alternateSteps, alternate);
        var header = MainHeader(options, sampling, quantization);
        var grid = Jpeg2000Header.ReadSize(header).Grid;
        var output = new ArrayBufferWriter<byte>();
        var packets = new List<Packet>();
        var payload = new ArrayBufferWriter<byte>();
        output.Write(header);
        if (componentStyle is { } declared)
        {
            WriteComponentMarkers(output, declared, alternateQuantization);
        }

        if (progressions is { InTileParts: false })
        {
            WriteProgressions(output, progressions.Volumes);
        }

        for (var tile = grid.Count - 1; tile >= 0; tile--)
        {
            token.ThrowIfCancellationRequested();
            packets.Clear();
            payload.Clear();
            var bounds = grid.GetTile(tile);
            for (var component = 0; component < sampling.Length; component++)
            {
                var part = new TileComponent(bounds, sampling[component], component);
                var custom = componentStyle?.Index == component;
                AddPackets(packets, part, custom ? alternate : options, custom ? alternateQuantization : quantization, token);
            }

            WriteTile(output, tile, packets, options, progressions, payload);
        }

        output.Write(Jpeg2000EncodeHeaders.EndMarker);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Serializes a matched COC and QCC pair (T.800 A.6.2 and A.6.5).</summary>
    /// <param name="output">The destination header.</param>
    /// <param name="style">The component's wavelet and precinct exponent.</param>
    /// <param name="quantization">The matching quantization payload.</param>
    internal static void WriteComponentMarkers(ArrayBufferWriter<byte> output, in Jpeg2000SubsampledInputComponentStyle style, ReadOnlySpan<byte> quantization)
    {
        const ushort CodingStyleComponent = 0xFF53;
        const ushort QuantizationComponent = 0xFF5D;
        const int CodingStyleComponentPrefixLength = 7;
        const int BlockExponent = 4;
        var length = CodingStyleComponentPrefixLength + style.Levels + 1;
        Span<byte> coding = stackalloc byte[CodingStyleComponentPrefixLength + Jpeg2000Header.MaximumDecodedLevels + 1];
        coding[0] = style.Index;
        coding[1] = 1;
        coding[sizeof(ushort)] = (byte)style.Levels;
        coding[CodingStyleComponentPrefixLength - sizeof(uint)] = BlockExponent;
        coding[sizeof(uint)] = BlockExponent;
        coding[CodingStyleComponentPrefixLength - sizeof(ushort)] = 0;
        coding[CodingStyleComponentPrefixLength - 1] = (byte)(style.QuantizationStep == 0F ? 1 : 0);
        coding[CodingStyleComponentPrefixLength..length].Fill(style.PrecinctExponent);
        WriteMarker(output, CodingStyleComponent, coding[..length]);

        const int MaximumSteps = 1 + (sizeof(ushort) * (1 + (Jpeg2000Header.MaximumDecodedLevels * Jpeg2000Subbands.DetailBands)));
        Span<byte> steps = stackalloc byte[MaximumSteps + 1];
        steps = steps[..(quantization.Length + 1)];
        steps[0] = style.Index;
        quantization.CopyTo(steps[1..]);
        WriteMarker(output, QuantizationComponent, steps);
    }

    /// <summary>Returns the centered value used to generate one component sample.</summary>
    /// <param name="x">The absolute component-grid column.</param>
    /// <param name="y">The absolute component-grid row.</param>
    /// <param name="component">The component index.</param>
    /// <param name="patterned">Whether to use a position-dependent value.</param>
    /// <returns>The deterministic level-shifted value.</returns>
    internal static int Sample(uint x, uint y, int component, bool patterned)
    {
        const int Step = 29;
        const int Base = -53;
        const int ColumnFactor = 13;
        const int RowFactor = 7;
        var constant = (component * Step) + Base;
        return patterned ? (sbyte)((x * ColumnFactor) + (y * RowFactor) + (uint)constant) : constant;
    }

    /// <summary>Rounds one test coordinate onto the first possible component sample.</summary>
    /// <param name="coordinate">The reference-grid coordinate.</param>
    /// <param name="spacing">The spacing between component samples.</param>
    /// <returns>The component-grid coordinate.</returns>
    internal static uint Ceiling(uint coordinate, int spacing) => (coordinate / (uint)spacing) + (coordinate % (uint)spacing == 0 ? 0U : 1U);

    /// <summary>Writes a tile in its default progression or using the supplied POC volumes.</summary>
    /// <param name="output">The encoded image writer.</param>
    /// <param name="tile">The tile's raster index.</param>
    /// <param name="packets">Every address and the first layer's compressed data.</param>
    /// <param name="options">The default progression and layer count.</param>
    /// <param name="progressions">The optional POC volumes.</param>
    /// <param name="payload">Reusable temporary packet storage.</param>
    private static void WriteTile(
        ArrayBufferWriter<byte> output,
        int tile,
        List<Packet> packets,
        in Jpeg2000SubsampledInputOptions options,
        Jpeg2000SubsampledInputProgressions? progressions,
        ArrayBufferWriter<byte> payload)
    {
        if (progressions is null)
        {
            WritePackets(payload, packets, options);
            Jpeg2000EncodeHeaders.WriteTile(output, tile, payload.WrittenSpan);
            return;
        }

        var emitted = new HashSet<PacketLayer>();
        for (var index = 0; index < progressions.Volumes.Length; index++)
        {
            var volume = progressions.Volumes[index];
            WriteVolumePackets(payload, packets, emitted, volume, options.Layers);
            if (!progressions.InTileParts)
            {
                continue;
            }

            WriteProgressionPart(output, payload.WrittenSpan, tile, (byte)index, (byte)progressions.Volumes.Length, volume);
            payload.Clear();
        }

        if (!progressions.InTileParts)
        {
            Jpeg2000EncodeHeaders.WriteTile(output, tile, payload.WrittenSpan);
        }
    }

    /// <summary>Serializes every as-yet absent packet inside a progression volume.</summary>
    /// <param name="output">The packet writer.</param>
    /// <param name="packets">Every available precinct address.</param>
    /// <param name="emitted">The packet identities sent by preceding volumes.</param>
    /// <param name="volume">The progression to serialize.</param>
    /// <param name="layers">The number of layers actually available in the tile.</param>
    private static void WriteVolumePackets(
        ArrayBufferWriter<byte> output,
        List<Packet> packets,
        HashSet<PacketLayer> emitted,
        Jpeg2000ProgressionVolumesVolume volume,
        int layers)
    {
        var window = new List<PacketLayer>();
        foreach (var packet in packets)
        {
            if (packet.Resolution < volume.FirstResolution || packet.Resolution >= volume.EndResolution
                || packet.Component < volume.FirstComponent || packet.Component >= volume.EndComponent)
            {
                continue;
            }

            for (var layer = 0; layer < Math.Min(layers, volume.EndLayer); layer++)
            {
                var item = new PacketLayer(packet, layer);
                if (emitted.Add(item))
                {
                    window.Add(item);
                }
            }
        }

        var order = volume.Order;
        window.Sort((first, second) => CompareLayers(first, second, order));
        foreach (var packet in window)
        {
            output.Write(packet.Layer == 0 ? packet.Address.Bytes : [0]);
        }
    }

    /// <summary>Compares explicit packet positions with the layer in its declared position in the sort key.</summary>
    /// <param name="first">The first packet.</param>
    /// <param name="second">The second packet.</param>
    /// <param name="order">The progression of this POC volume.</param>
    /// <returns>The relative packet order.</returns>
    private static int CompareLayers(in PacketLayer first, in PacketLayer second, Jpeg2000Progression order)
    {
        var layer = first.Layer.CompareTo(second.Layer);
        var resolution = first.Address.Resolution.CompareTo(second.Address.Resolution);
        var address = Compare(first.Address, second.Address, order);
        return order switch
        {
            Jpeg2000Progression.LayerResolutionComponentPosition => FirstDifference(layer, resolution, address),
            Jpeg2000Progression.ResolutionLayerComponentPosition => FirstDifference(resolution, layer, address),
            _ => FirstDifference(address, layer, 0),
        };
    }

    /// <summary>Writes a tile-part whose first packet belongs to one locally declared progression volume.</summary>
    /// <param name="output">The encoded image writer.</param>
    /// <param name="packets">The packet bytes in this part.</param>
    /// <param name="tile">The raster tile index.</param>
    /// <param name="number">The tile-part number.</param>
    /// <param name="total">The total number of tile-parts.</param>
    /// <param name="volume">The progression declared before these packets.</param>
    private static void WriteProgressionPart(
        ArrayBufferWriter<byte> output,
        ReadOnlySpan<byte> packets,
        int tile,
        byte number,
        byte total,
        Jpeg2000ProgressionVolumesVolume volume)
    {
        const int StartOfTilePartBytes = 12;
        const int TileLengthIndex = sizeof(uint) + sizeof(ushort);
        var original = new ArrayBufferWriter<byte>();
        Jpeg2000EncodeHeaders.WriteTile(original, tile, packets);
        Span<byte> header = stackalloc byte[StartOfTilePartBytes];
        original.WrittenSpan[..StartOfTilePartBytes].CopyTo(header);
        header[^sizeof(ushort)] = number;
        header[^1] = total;
        var length = original.WrittenCount + sizeof(uint) + Jpeg2000ProgressionVolumes.VolumeBytes;
        BinaryPrimitives.WriteInt32BigEndian(header[TileLengthIndex..], length);
        output.Write(header);
        WriteProgressions(output, [volume]);
        output.Write(original.WrittenSpan[StartOfTilePartBytes..]);
    }

    /// <summary>Writes the explicit progression volumes as a standard POC segment.</summary>
    /// <param name="output">The marker writer.</param>
    /// <param name="volumes">The ordered packet volumes.</param>
    private static void WriteProgressions(ArrayBufferWriter<byte> output, ReadOnlySpan<Jpeg2000ProgressionVolumesVolume> volumes)
    {
        const int LayerEndIndex = 2;
        const int ResolutionEndIndex = 4;
        const int ComponentEndIndex = 5;
        const ushort ProgressionMarker = 0xFF5F;
        const int Size = Jpeg2000ProgressionVolumes.VolumeBytes;
        var bytes = new byte[volumes.Length * Size];
        for (var index = 0; index < volumes.Length; index++)
        {
            var volume = volumes[index];
            var record = bytes.AsSpan(index * Size, Size);
            record[0] = (byte)volume.FirstResolution;
            record[1] = (byte)volume.FirstComponent;
            BinaryPrimitives.WriteUInt16BigEndian(record[LayerEndIndex..], (ushort)volume.EndLayer);
            record[ResolutionEndIndex] = (byte)volume.EndResolution;
            record[ComponentEndIndex] = (byte)volume.EndComponent;
            record[^1] = (byte)volume.Order;
        }

        WriteMarker(output, ProgressionMarker, bytes);
    }

    /// <summary>Writes a length-delimited marker segment.</summary>
    /// <param name="output">The destination header.</param>
    /// <param name="code">The marker code.</param>
    /// <param name="data">The marker payload.</param>
    private static void WriteMarker(ArrayBufferWriter<byte> output, ushort code, ReadOnlySpan<byte> data)
    {
        var header = output.GetSpan(sizeof(uint));
        BinaryPrimitives.WriteUInt16BigEndian(header, code);
        BinaryPrimitives.WriteUInt16BigEndian(header[sizeof(ushort)..], (ushort)(data.Length + sizeof(ushort)));
        output.Advance(sizeof(uint));
        output.Write(data);
    }

    /// <summary>Sets origin, spacing and progression in a synthetic SIZ/COD pair.</summary>
    /// <param name="options">The coding and tile layout.</param>
    /// <param name="sampling">The component spacings.</param>
    /// <param name="quantization">The QCD payload to include.</param>
    /// <returns>The serialized main header.</returns>
    private static byte[] MainHeader(in Jpeg2000SubsampledInputOptions options, ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling, ReadOnlySpan<byte> quantization)
    {
        Span<byte> precincts = stackalloc byte[Jpeg2000Header.MaximumLevels + 1];
        precincts = precincts[..(options.Levels + 1)];
        precincts.Fill(options.PrecinctExponent);
        var shape = Jpeg2000EncodingOptions.Default with
        {
            TileSize = options.Tile,
            DecompositionLevels = options.Levels,
            QualityLayers = options.Layers,
            QuantizationStep = options.QuantizationStep,
        };

        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000EncodeHeaders.WriteMain(encoded, options.Size, sampling.Length, shape, precincts, quantization);
        var bytes = encoded.WrittenSpan.ToArray();
        var left = options.OddOrigin ? Origin : 0;
        var tileLeft = options.OddOrigin ? TileOrigin : 0;
        WritePoint(bytes.AsSpan(LimitsOffset), left + (uint)options.Size.Width, left + (uint)options.Size.Height);
        WritePoint(bytes.AsSpan(OriginOffset), left, left);
        WritePoint(bytes.AsSpan(TileOriginOffset), tileLeft, tileLeft);
        for (var component = 0; component < sampling.Length; component++)
        {
            var offset = ComponentOffset + (component * ComponentBytes);
            var (horizontal, vertical) = sampling[component];
            bytes[offset + 1] = horizontal;
            bytes[offset + ComponentBytes - 1] = vertical;
        }

        var codingStyleDefault = ComponentOffset + (sampling.Length * ComponentBytes);
        bytes[codingStyleDefault + ProgressionOffset] = (byte)options.Order;
        bytes[codingStyleDefault + CodeBlockStyleOffset] = 0;
        return bytes;
    }

    /// <summary>Creates the QCD payload for the chosen wavelet and quantization step.</summary>
    /// <param name="scratch">The scratch span for scalar steps.</param>
    /// <param name="options">The transform and wavelet levels.</param>
    /// <returns>The QCD payload.</returns>
    private static ReadOnlySpan<byte> Quantizer(Span<byte> scratch, in Jpeg2000SubsampledInputOptions options) => options.QuantizationStep == 0F
        ? Jpeg2000EncodeHeaders.QuantizationFor(options.Levels)
        : scratch[..Jpeg2000EncodeQuantization.Write(scratch, options.QuantizationStep, options.Levels)];

    /// <summary>Writes adjacent 32-bit coordinates in a SIZ marker.</summary>
    /// <param name="output">The marker field span.</param>
    /// <param name="x">The first coordinate.</param>
    /// <param name="y">The second coordinate.</param>
    private static void WritePoint(Span<byte> output, uint x, uint y)
    {
        BinaryPrimitives.WriteUInt32BigEndian(output, x);
        BinaryPrimitives.WriteUInt32BigEndian(output[sizeof(uint)..], y);
    }

    /// <summary>Writes all occupied precincts of one tile-component into separately sortable packet records.</summary>
    /// <param name="packets">The destination packet list.</param>
    /// <param name="component">The tile bounds and component spacing.</param>
    /// <param name="options">The wavelet and sample pattern.</param>
    /// <param name="quantization">The effective QCD payload.</param>
    /// <param name="token">Cancels coefficient coding.</param>
    private static void AddPackets(List<Packet> packets, in TileComponent component, in Jpeg2000SubsampledInputOptions options, ReadOnlySpan<byte> quantization, CancellationToken token)
    {
        var bounds = component.Bounds;
        if (!bounds.HasSamples)
        {
            return;
        }

        var size = bounds.Size;
        var plane = new short[size.Width * size.Height];
        for (var row = 0; row < size.Height; row++)
        {
            for (var column = 0; column < size.Width; column++)
            {
                plane[(row * size.Width) + column] = (short)Sample(bounds.Left + (uint)column, bounds.Top + (uint)row, component.Index, options.Patterned);
            }
        }

        Transform(plane, bounds, options, quantization, token);
        for (var level = 0; level <= options.Levels; level++)
        {
            var reduction = options.Levels - level;
            var current = bounds.Reduce(reduction);
            if (current.HasSamples)
            {
                AddResolution(packets, plane, component, new(current, size.Width, level, reduction, options.PrecinctExponent), quantization, token);
            }
        }
    }

    /// <summary>Applies a reversible or irreversible wavelet to the original plane.</summary>
    /// <param name="plane">The source samples and final packed coefficients.</param>
    /// <param name="bounds">The absolute tile-component bounds.</param>
    /// <param name="options">The specified wavelet and decomposition levels.</param>
    /// <param name="quantization">The effective QCD payload.</param>
    /// <param name="token">Cancels forward lifting and quantization.</param>
    private static void Transform(Span<short> plane, Jpeg2000Bounds bounds, in Jpeg2000SubsampledInputOptions options, ReadOnlySpan<byte> quantization, CancellationToken token)
    {
        var distance = Math.Max(bounds.Size.Width, bounds.Size.Height);
        if (options.QuantizationStep == 0F)
        {
            Jpeg2000Forward53Grid.Decompose(plane, bounds, options.Levels, new short[distance], token);
            return;
        }

        var coefficients = new float[plane.Length];
        for (var index = 0; index < plane.Length; index++)
        {
            coefficients[index] = plane[index];
        }

        Jpeg2000ForwardLines.Decompose(coefficients, bounds, options.Levels, new float[distance], token);
        Jpeg2000EncodeQuantization.Apply(coefficients, plane, quantization, token);
    }

    /// <summary>Encodes one code-block per band in each precinct and assigns its reference-grid position.</summary>
    /// <param name="packets">The destination packet list.</param>
    /// <param name="plane">The packed wavelet coefficients.</param>
    /// <param name="component">The full reference tile and sampling.</param>
    /// <param name="resolution">The current geometry and packed row stride.</param>
    /// <param name="quantization">The reversible quantization marker payload.</param>
    /// <param name="token">Cancels packet writing.</param>
    private static void AddResolution(List<Packet> packets, ReadOnlySpan<short> plane, in TileComponent component, in Resolution resolution, ReadOnlySpan<byte> quantization, CancellationToken token)
    {
        const int PacketSpace = 4096;
        const int AxisExponentMask = 0x0F;
        var side = 1U << (resolution.PrecinctExponent & AxisExponentMask);
        var grid = Jpeg2000PrecinctGrid.Create(resolution.Bounds, new((int)side, (int)side));
        var blockSize = grid.LimitBlocks(new(Jpeg2000Encoder.TileSide, Jpeg2000Encoder.TileSide), resolution.Index);
        Span<Jpeg2000TileBand> full = stackalloc Jpeg2000TileBand[Jpeg2000Subbands.DetailBands];
        var count = Jpeg2000Subbands.Prepare(resolution.Bounds, resolution.Index, quantization, blockSize, full);
        Span<Jpeg2000TileBand> clips = stackalloc Jpeg2000TileBand[Jpeg2000Subbands.DetailBands];
        Span<byte> scratch = stackalloc byte[PacketSpace];
        for (var row = 0; row < grid.Count.Height; row++)
        {
            for (var column = 0; column < grid.Count.Width; column++)
            {
                var precinct = grid.Get(column, row);
                Jpeg2000PrecinctBands.Clip(resolution.Bounds, precinct, full[..count], blockSize, clips[..count]);
                var length = EncodePacket(plane, resolution.Stride, clips[..count], scratch, token);
                var x = ReferencePosition(precinct.Left, component.Tile.Left, component.Spacing.Horizontal << resolution.Reduction, side);
                var y = ReferencePosition(precinct.Top, component.Tile.Top, component.Spacing.Vertical << resolution.Reduction, side);
                packets.Add(new(scratch[..length].ToArray(), resolution.Index, component.Index, x, y));
            }
        }
    }

    /// <summary>Serializes the bounded packets and an optional empty second quality layer.</summary>
    /// <param name="payload">The tile packet writer.</param>
    /// <param name="packets">The nonoverlapping component precincts.</param>
    /// <param name="options">The packet order and quality-layer count.</param>
    private static void WritePackets(ArrayBufferWriter<byte> payload, List<Packet> packets, in Jpeg2000SubsampledInputOptions options)
    {
        var order = options.Order;
        packets.Sort((first, second) => Compare(first, second, order));
        var all = CollectionsMarshal.AsSpan(packets);
        switch (order)
        {
            case Jpeg2000Progression.LayerResolutionComponentPosition:
                {
                    WriteGroup(payload, all, options.Layers);
                    break;
                }

            case Jpeg2000Progression.ResolutionLayerComponentPosition:
                {
                    for (var first = 0; first < all.Length;)
                    {
                        var end = first + 1;
                        while (end < all.Length && all[end].Resolution == all[first].Resolution)
                        {
                            end++;
                        }

                        WriteGroup(payload, all[first..end], options.Layers);
                        first = end;
                    }

                    break;
                }

            default:
                {
                    for (var index = 0; index < all.Length; index++)
                    {
                        WriteGroup(payload, all.Slice(index, 1), options.Layers);
                    }

                    break;
                }
        }
    }

    /// <summary>Writes the first layer's packets followed by empty refinement packets in the same order.</summary>
    /// <param name="payload">The tile packet writer.</param>
    /// <param name="group">The addresses serialized together in this progression.</param>
    /// <param name="layers">The quality-layer count.</param>
    private static void WriteGroup(ArrayBufferWriter<byte> payload, ReadOnlySpan<Packet> group, int layers)
    {
        foreach (ref readonly var packet in group)
        {
            payload.Write(packet.Bytes);
        }

        var empty = (layers - 1) * group.Length;
        payload.GetSpan(empty)[..empty].Clear();
        payload.Advance(empty);
    }

    /// <summary>Writes a packet containing at most one code-block from each subband.</summary>
    /// <param name="coefficients">The tile-component coefficients.</param>
    /// <param name="stride">The number of coefficients in a row.</param>
    /// <param name="bands">The precinct's clipped subbands.</param>
    /// <param name="scratch">Temporary packet bytes.</param>
    /// <param name="token">Cancels codeword encoding.</param>
    /// <returns>The final packet length.</returns>
    private static int EncodePacket(ReadOnlySpan<short> coefficients, int stride, ReadOnlySpan<Jpeg2000TileBand> bands, Span<byte> scratch, CancellationToken token)
    {
        Span<Jpeg2000EncodePacketBlock> blocks = stackalloc Jpeg2000EncodePacketBlock[Jpeg2000Subbands.DetailBands];
        var body = Jpeg2000EncodePacket.MaximumHeaderBytes;
        for (var band = 0; band < bands.Length; band++)
        {
            var block = Jpeg2000EncodeBlock.WriteBand(coefficients, stride, bands[band], scratch[body..], token);
            blocks[band] = block;
            if (block.Length != 0)
            {
                body += block.Length + 1;
            }
        }

        return Jpeg2000EncodePacket.Write(scratch, blocks[..bands.Length]);
    }

    /// <summary>Projects a clipped precinct's first position to the absolute reference grid.</summary>
    /// <param name="first">The first component coordinate in the clipped precinct.</param>
    /// <param name="tileStart">The tile origin in the reference grid.</param>
    /// <param name="spacing">The reference-grid spacing at this resolution.</param>
    /// <param name="side">The precinct size in component-resolution samples.</param>
    /// <returns>The position at which Annex B visits this precinct.</returns>
    private static uint ReferencePosition(uint first, uint tileStart, int spacing, uint side) => first % side == 0 ? first * (uint)spacing : tileStart;

    /// <summary>Compares packet addresses in one of the five Annex B progressions.</summary>
    /// <param name="first">The first address.</param>
    /// <param name="second">The second address.</param>
    /// <param name="order">The signalled progression.</param>
    /// <returns>The relative transmission order.</returns>
    private static int Compare(in Packet first, in Packet second, Jpeg2000Progression order)
    {
        var resolution = first.Resolution.CompareTo(second.Resolution);
        var component = first.Component.CompareTo(second.Component);
        var row = first.Y.CompareTo(second.Y);
        var position = row == 0 ? first.X.CompareTo(second.X) : row;
        return order switch
        {
            Jpeg2000Progression.ResolutionPositionComponentLayer => FirstDifference(resolution, position, component),
            Jpeg2000Progression.PositionComponentResolutionLayer => FirstDifference(position, component, resolution),
            Jpeg2000Progression.ComponentPositionResolutionLayer => FirstDifference(component, position, resolution),
            _ => FirstDifference(resolution, component, position),
        };
    }

    /// <summary>Returns the first nonzero key comparison.</summary>
    /// <param name="first">The primary key comparison.</param>
    /// <param name="second">The secondary key comparison.</param>
    /// <param name="third">The final tie breaker.</param>
    /// <returns>The sign of the earliest differing key.</returns>
    private static int FirstDifference(int first, int second, int third)
    {
        if (first != 0)
        {
            return first;
        }

        return second != 0 ? second : third;
    }

    /// <summary>The absolute tile and one component's position in packet order.</summary>
    /// <param name="Tile">The reference-grid tile rectangle.</param>
    /// <param name="Spacing">The component's lattice spacing.</param>
    /// <param name="Index">The component index.</param>
    private readonly record struct TileComponent(Jpeg2000Bounds Tile, Jpeg2000SubsampledInputSampling Spacing, int Index)
    {
        /// <summary>Gets the tile clipped to the component's lattice.</summary>
        internal Jpeg2000Bounds Bounds => new(
            Ceiling(Tile.Left, Spacing.Horizontal),
            Ceiling(Tile.Top, Spacing.Vertical),
            Ceiling(Tile.Right, Spacing.Horizontal),
            Ceiling(Tile.Bottom, Spacing.Vertical));
    }

    /// <summary>The geometry used to extract one level's precinct packets.</summary>
    /// <param name="Bounds">The tile-component bounds at this level.</param>
    /// <param name="Stride">The coefficient plane stride.</param>
    /// <param name="Index">The resolution number.</param>
    /// <param name="Reduction">The logarithm of the wavelet spacing.</param>
    /// <param name="PrecinctExponent">The packed precinct width and height exponents.</param>
    private readonly record struct Resolution(Jpeg2000Bounds Bounds, int Stride, int Index, int Reduction, byte PrecinctExponent);

    /// <summary>A first-layer packet and the keys that control its transmission order.</summary>
    /// <param name="Bytes">The complete serialized packet.</param>
    /// <param name="Resolution">The resolution number.</param>
    /// <param name="Component">The component number.</param>
    /// <param name="X">The absolute reference-grid column.</param>
    /// <param name="Y">The absolute reference-grid row.</param>
    private readonly record struct Packet(byte[] Bytes, int Resolution, int Component, uint X, uint Y);

    /// <summary>The identity of one packet in the complete tile.</summary>
    /// <param name="Address">The packet's component, resolution and precinct.</param>
    /// <param name="Layer">The quality layer index.</param>
    private readonly record struct PacketLayer(Packet Address, int Layer);
}
