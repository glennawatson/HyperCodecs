// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds independently checkable RGB components from the released grayscale codeword.</summary>
internal static class Jpeg2000ComponentInput
{
    /// <summary>The complete size of the generated scalar-derived QCC marker.</summary>
    internal const int ComponentMarkerBytes = sizeof(uint) + 1 + 1 + sizeof(ushort);

    /// <summary>The complete size of the generated scalar-derived QCD marker.</summary>
    internal const int DefaultMarkerBytes = sizeof(uint) + 1 + sizeof(ushort);

    /// <summary>The component count of the generated codestream.</summary>
    private const byte RedGreenBlue = 3;

    /// <summary>The body size of one SIZ component descriptor.</summary>
    private const int DescriptorLength = 3;

    /// <summary>The additional SIZ component descriptors for green and blue.</summary>
    private const int AddedSize = (RedGreenBlue - 1) * DescriptorLength;

    /// <summary>The bytes from the SOT marker to Psot.</summary>
    private const int PartLength = sizeof(uint) + sizeof(ushort);

    /// <summary>The complete SOT marker length before other header markers.</summary>
    private const int StartPartLength = PartLength + sizeof(uint) + sizeof(ushort);

    /// <summary>The scalar derived quantization form, with one word for the LL band.</summary>
    private const byte Derived = 1;

    /// <summary>The exponent mask in the two-byte scalar step in T.800 Table A.30.</summary>
    private const ushort Exponent = 0xF800;

    /// <summary>The main-header red step's mantissa.</summary>
    private const ushort MainRed = 0x7FF;

    /// <summary>The main-header green step's mantissa.</summary>
    private const ushort MainGreen = 0x430;

    /// <summary>The blue step's mantissa.</summary>
    private const ushort Blue = 0x111;

    /// <summary>The tile-header red step's mantissa.</summary>
    private const ushort TileRed = 0x030;

    /// <summary>The tile-wide default step's mantissa.</summary>
    private const ushort TileDefault = 0x5FA;

    /// <summary>The marker scope to exercise.</summary>
    internal enum Scope
    {
        /// <summary>Only main-header QCC markers.</summary>
        MainOnly = 0,

        /// <summary>Tile QCC overrides some components while other components inherit main QCC.</summary>
        TileInherited = 1,

        /// <summary>Tile QCD overrides inherited QCC, but local QCC still has priority.</summary>
        TileDefault = 2,

        /// <summary>All three components use the default QCD, with no component markers.</summary>
        Shared = 3,
    }

    /// <summary>Builds a three-component codestream with identical coefficients and distinct quantization steps.</summary>
    /// <param name="source">The released grayscale codestream with no wavelet decompositions.</param>
    /// <param name="options">The progression, number of layers and marker precedence to exercise.</param>
    /// <param name="token">Cancels reading or assembling the input.</param>
    /// <returns>The RGB codestream and separately decodable grayscale references.</returns>
    internal static Jpeg2000ComponentInputSample Build(ReadOnlySpan<byte> source, Jpeg2000ComponentInputOptions options, CancellationToken token)
    {
        var gray = Jpeg2000IrreversibleInput.Build(source, Derived, token);
        var layout = Jpeg2000Header.ReadSize(gray);
        var main = Jpeg2000Header.ReadMainHeader(gray, layout, token);
        var step = gray.AsSpan(main.QuantizationOffset, main.QuantizationLength);
        var sourceImage = ReadPackets(gray, options, token);
        var output = new ArrayBufferWriter<byte>(gray.Length * RedGreenBlue);
        WriteMain(output, sourceImage, layout.Position, options.Progression);
        var mainMarkers = output.WrittenCount;
        WriteMainMarkers(output, step, options.Scope);
        var part = output.WrittenCount;
        output.Write(sourceImage.Prefix.Slice(sourceImage.FirstTile, StartPartLength));
        var tileMarkers = output.WrittenCount;
        WriteTileMarkers(output, step, options.Scope);
        output.Write(sourceImage.Prefix[(sourceImage.FirstTile + StartPartLength)..]);
        WritePackets(output, sourceImage, options.Progression);
        output.Write(gray.AsSpan(gray.Length - sizeof(ushort)));
        return Finish(output, gray, main.QuantizationOffset, options.Scope, new(mainMarkers, part, tileMarkers));
    }

    /// <summary>Gets the source headers and one or two packets supplying the common coefficients.</summary>
    /// <param name="gray">The single-layer irreversible grayscale codestream.</param>
    /// <param name="options">The progression and layer count.</param>
    /// <param name="token">Cancels reading the source markers.</param>
    /// <returns>The bounded header and packet ranges.</returns>
    private static Packets ReadPackets(ReadOnlySpan<byte> gray, Jpeg2000ComponentInputOptions options, CancellationToken token)
    {
        var block = Jpeg2000SingleBlockFixture.Read(gray, token);
        if (!options.Layered)
        {
            return new(gray[..block.PacketStart], gray[block.PacketStart..^sizeof(ushort)], [], block.FirstTile, block.Coding);
        }

        var sample = Jpeg2000LayerInput.Build(gray, new(0, options.Progression, UseTileParts: false, ZeroLengthFirst: false), token);
        return new(
            sample.Data.AsSpan(0, sample.InitialPacket),
            sample.Data.AsSpan(sample.InitialPacket, sample.RefinementPacket - sample.InitialPacket),
            sample.Data.AsSpan(sample.RefinementPacket, sample.Data.Length - sample.RefinementPacket - sizeof(ushort)),
            block.FirstTile,
            block.Coding);
    }

    /// <summary>Expands SIZ to three full-resolution components and keeps the scalar coding settings.</summary>
    /// <param name="output">The RGB codestream writer.</param>
    /// <param name="source">The original headers and packet boundaries.</param>
    /// <param name="endOfSize">The position following SIZ.</param>
    /// <param name="progression">The selected packet progression.</param>
    private static void WriteMain(ArrayBufferWriter<byte> output, scoped Packets source, int endOfSize, Jpeg2000Progression progression)
    {
        var header = output.GetSpan(source.FirstTile + AddedSize);
        source.Prefix[..endOfSize].CopyTo(header);
        header[endOfSize - DescriptorLength - 1] = RedGreenBlue;
        source.Prefix.Slice(endOfSize - DescriptorLength, DescriptorLength).CopyTo(header[endOfSize..]);
        source.Prefix.Slice(endOfSize - DescriptorLength, DescriptorLength).CopyTo(header[(endOfSize + DescriptorLength)..]);
        source.Prefix[endOfSize..source.FirstTile].CopyTo(header[(endOfSize + AddedSize)..]);
        var length = BinaryPrimitives.ReadUInt16BigEndian(header[sizeof(uint)..]);
        BinaryPrimitives.WriteUInt16BigEndian(header[sizeof(uint)..], (ushort)(length + AddedSize));
        header[source.Coding + AddedSize + 1] = (byte)progression;
        output.Advance(source.FirstTile + AddedSize);
    }

    /// <summary>Writes the packet sequence for the three components in the signalled progression order.</summary>
    /// <param name="output">The RGB codestream writer.</param>
    /// <param name="packets">The common source packets.</param>
    /// <param name="progression">The ordering of the first and refinement packets.</param>
    private static void WritePackets(ArrayBufferWriter<byte> output, scoped Packets packets, Jpeg2000Progression progression)
    {
        var componentFirst = progression > Jpeg2000Progression.ResolutionLayerComponentPosition;
        for (var component = 0; component < RedGreenBlue; component++)
        {
            output.Write(packets.First);
            if (componentFirst)
            {
                output.Write(packets.Refine);
            }
        }

        if (!componentFirst)
        {
            for (var component = 0; component < RedGreenBlue; component++)
            {
                output.Write(packets.Refine);
            }
        }
    }

    /// <summary>Writes the optional tile quantizers with QCC both before and after QCD.</summary>
    /// <param name="output">The RGB codestream writer.</param>
    /// <param name="step">The source QCD payload.</param>
    /// <param name="scope">The desired marker scope.</param>
    private static void WriteTileMarkers(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> step, Scope scope)
    {
        if (scope is Scope.MainOnly or Scope.Shared)
        {
            return;
        }

        WriteComponent(output, step, 0, TileRed);
        if (scope == Scope.TileDefault)
        {
            var marker = output.GetSpan(DefaultMarkerBytes);
            BinaryPrimitives.WriteUInt32BigEndian(marker, 0xFF5C0005);
            WriteStep(marker[sizeof(uint)..], step, TileDefault);
            output.Advance(DefaultMarkerBytes);
        }

        WriteComponent(output, step, RedGreenBlue - 1, Blue);
    }

    /// <summary>Writes the main-header QCC declarations for the selected scope.</summary>
    /// <param name="output">The RGB codestream writer.</param>
    /// <param name="step">The source QCD payload.</param>
    /// <param name="scope">The scope and precedence to exercise.</param>
    private static void WriteMainMarkers(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> step, Scope scope)
    {
        if (scope == Scope.Shared)
        {
            return;
        }

        WriteComponent(output, step, 0, MainRed);
        WriteComponent(output, step, 1, MainGreen);
        if (scope == Scope.MainOnly)
        {
            WriteComponent(output, step, RedGreenBlue - 1, Blue);
        }
    }

    /// <summary>Writes an A.6.5 marker for one component with the source exponent intact.</summary>
    /// <param name="output">The RGB codestream writer.</param>
    /// <param name="step">The source QCD payload.</param>
    /// <param name="component">The component index from SIZ.</param>
    /// <param name="mantissa">The component's step-size mantissa.</param>
    private static void WriteComponent(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> step, byte component, ushort mantissa)
    {
        var marker = output.GetSpan(ComponentMarkerBytes);
        BinaryPrimitives.WriteUInt32BigEndian(marker, 0xFF5D0006);
        marker[sizeof(uint)] = component;
        WriteStep(marker[(sizeof(uint) + 1)..], step, mantissa);
        output.Advance(ComponentMarkerBytes);
    }

    /// <summary>Retains the coding depth while changing the reconstructed scalar values.</summary>
    /// <param name="destination">The new quantizer payload.</param>
    /// <param name="source">The original step's guard bits, style and exponent.</param>
    /// <param name="mantissa">The new step-size mantissa.</param>
    private static void WriteStep(Span<byte> destination, ReadOnlySpan<byte> source, ushort mantissa)
    {
        destination[0] = source[0];
        var word = BinaryPrimitives.ReadUInt16BigEndian(source[1..]);
        BinaryPrimitives.WriteUInt16BigEndian(destination[1..], (ushort)((word & Exponent) | mantissa));
    }

    /// <summary>Finalizes the markers and builds three grayscale images with the expected step sizes.</summary>
    /// <param name="output">The assembled RGB codestream.</param>
    /// <param name="gray">The standalone grayscale reference codestream.</param>
    /// <param name="step">The QCD payload position in the grayscale header.</param>
    /// <param name="scope">The requested quantization precedence.</param>
    /// <param name="markers">The modified marker boundaries.</param>
    /// <returns>The completed RGB codestream and grayscale references.</returns>
    private static Jpeg2000ComponentInputSample Finish(ArrayBufferWriter<byte> output, byte[] gray, int step, Scope scope, Jpeg2000ComponentInputMarkerPositions markers)
    {
        var result = output.WrittenSpan.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(markers.Part + PartLength), result.Length - markers.Part - sizeof(ushort));
        if (scope == Scope.Shared)
        {
            return new(result, gray, gray, gray, markers);
        }

        return new(
            result,
            Reference(gray, step, scope == Scope.MainOnly ? MainRed : TileRed),
            Reference(gray, step, scope == Scope.TileDefault ? TileDefault : MainGreen),
            Reference(gray, step, Blue),
            markers);
    }

    /// <summary>Copies the grayscale reference with an adjusted scalar step in QCD.</summary>
    /// <param name="gray">The original grayscale codestream.</param>
    /// <param name="step">The offset to its QCD payload.</param>
    /// <param name="mantissa">The selected step-size mantissa.</param>
    /// <returns>The adjusted reference codestream.</returns>
    private static byte[] Reference(byte[] gray, int step, ushort mantissa)
    {
        var data = gray.AsSpan().ToArray();
        WriteStep(data.AsSpan(step), gray.AsSpan(step), mantissa);
        return data;
    }

    /// <summary>The header and packet ranges of the source grayscale codestream.</summary>
    /// <param name="prefix">The header up to the first packet.</param>
    /// <param name="first">The first layer's packet.</param>
    /// <param name="refine">The refinement packet, if present.</param>
    /// <param name="firstTile">The SOT position.</param>
    /// <param name="coding">The COD payload position.</param>
    private readonly ref struct Packets(ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> first, ReadOnlySpan<byte> refine, int firstTile, int coding)
    {
        /// <summary>Gets the header up to the first packet.</summary>
        internal ReadOnlySpan<byte> Prefix { get; } = prefix;

        /// <summary>Gets the first layer's packet.</summary>
        internal ReadOnlySpan<byte> First { get; } = first;

        /// <summary>Gets the optional refinement packet.</summary>
        internal ReadOnlySpan<byte> Refine { get; } = refine;

        /// <summary>Gets the SOT position.</summary>
        internal int FirstTile { get; } = firstTile;

        /// <summary>Gets the COD payload position.</summary>
        internal int Coding { get; } = coding;
    }
}
