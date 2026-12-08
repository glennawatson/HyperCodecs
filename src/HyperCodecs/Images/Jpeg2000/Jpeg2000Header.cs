// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads and validates JPEG 2000 codestream marker segments.</summary>
internal static class Jpeg2000Header
{
    /// <summary>The largest side of a Part 1 code-block, before adding its border.</summary>
    internal const int MaximumBlockSide = 1 << 10;

    /// <summary>The base-two offset stored in the COD width and height fields.</summary>
    internal const int MinimumBlockExponent = 2;

    /// <summary>The largest number of unpadded coefficients in a Part 1 code-block.</summary>
    internal const int MaximumBlockArea = 1 << 12;

    /// <summary>The decomposition count covered by the small-tile and stack-backed fast paths.</summary>
    internal const int MaximumLevels = 6;

    /// <summary>The largest decomposition count allowed in SPcod and SPcoc (T.800 Table A.15).</summary>
    internal const int MaximumDecodedLevels = 32;

    /// <summary>The number of full-resolution components in a supported color codestream.</summary>
    internal const int ColorComponents = 3;

    /// <summary>The largest full-resolution component count, including opacity.</summary>
    internal const int MaximumComponents = ColorComponents + 1;

    /// <summary>The largest supported component count for native planar reading and writing.</summary>
    internal const int MaximumNativeComponents = 32;

    /// <summary>The largest component count declared by T.800 Table A.10.</summary>
    internal const int MaximumCodestreamComponents = 16_384;

    /// <summary>The main-header packed packet header marker (T.800 A.7.4).</summary>
    internal const ushort MainPackedPackets = 0xFF60;

    /// <summary>The tile-part packed packet header marker (T.800 A.7.5).</summary>
    internal const ushort TilePackedPackets = 0xFF61;

    /// <summary>The expected start-of-tile-part marker.</summary>
    internal const ushort StartTilePart = 0xFF90;

    /// <summary>The start-of-data marker.</summary>
    internal const ushort StartData = 0xFF93;

    /// <summary>The extended marker table for QCC.</summary>
    private const int QuantizationTable = 0;

    /// <summary>The extended marker table for COC.</summary>
    private const int CodingTable = 1;

    /// <summary>The extended marker table for RGN.</summary>
    private const int RegionTable = 2;

    /// <summary>The first component descriptor in the SIZ payload.</summary>
    private const int SizeFixedBytes = 36;

    /// <summary>The number of bytes in one SIZ component descriptor.</summary>
    private const int SizeComponentBytes = 3;

    /// <summary>The end-of-codestream marker.</summary>
    private const ushort EndCodestream = 0xFFD9;

    /// <summary>The payload size of the fixed-length SOT marker segment.</summary>
    private const int StartOfTilePartSize = 8;

    /// <summary>The minimum tile-part size, including SOT, its length and SOD.</summary>
    private const int MinimumTilePartBytes = StartOfTilePartSize + sizeof(ushort) + sizeof(ushort) + sizeof(ushort);

    /// <summary>The default coding style marker.</summary>
    private const ushort CodingStyle = 0xFF52;

    /// <summary>The component coding style override (T.800 A.6.2).</summary>
    private const ushort ComponentCodingMarker = 0xFF53;

    /// <summary>The default quantization marker.</summary>
    private const ushort Quantization = 0xFF5C;

    /// <summary>The quantization marker for one component.</summary>
    private const ushort ComponentQuantization = 0xFF5D;

    /// <summary>The component region-of-interest marker.</summary>
    private const ushort RegionOfInterest = 0xFF5E;

    /// <summary>The progression order change marker (T.800 A.6.6).</summary>
    private const ushort ProgressionChange = 0xFF5F;

    /// <summary>The optional tile-part lengths index in the main header.</summary>
    private const ushort TileLengths = 0xFF55;

    /// <summary>The optional packet lengths index in the main header.</summary>
    private const ushort MainPacketLengths = 0xFF57;

    /// <summary>The optional packet lengths index in a tile-part header.</summary>
    private const ushort TilePacketLengths = 0xFF58;

    /// <summary>The comment marker.</summary>
    private const ushort Comment = 0xFF64;

    /// <summary>The range of lengthless markers that a Part 1 decoder skips (T.800 A.1.3).</summary>
    private const ushort FirstReservedMarker = 0xFF30;

    /// <summary>The inclusive end of the lengthless marker range.</summary>
    private const ushort LastReservedMarker = 0xFF3F;

    /// <summary>The length of COD before the optional precinct table.</summary>
    private const int CodingPrefixLength = 5;

    /// <summary>The offset of the number of quality layers in COD.</summary>
    private const int LayersIndex = 2;

    /// <summary>The offset of the code-block style in COD.</summary>
    private const int StyleField = 3;

    /// <summary>The offset of the wavelet transform identifier in COD.</summary>
    private const int WaveletIndex = 4;

    /// <summary>The Scod bit that adds a precinct size table to COD.</summary>
    private const int ExplicitPrecincts = 0x01;

    /// <summary>The Scod bits supported by the inline packet reader.</summary>
    private const Jpeg2000PacketMarkers PacketMarkers = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader;

    /// <summary>Reads the dimensions and component layout from SIZ.</summary>
    /// <param name="source">The codestream starting with SOC and SIZ.</param>
    /// <returns>The parsed layout.</returns>
    /// <exception cref="InvalidDataException">The codestream dimensions are invalid.</exception>
    internal static Jpeg2000HeaderLayout ReadSize(ReadOnlySpan<byte> source)
    {
        const int ComponentCountOffset = SizeFixedBytes - sizeof(ushort);
        if (!source.StartsWith(Jpeg2000Image.CodestreamSignature))
        {
            throw new InvalidDataException("Missing JPEG 2000 codestream markers.");
        }

        var cursor = Jpeg2000Image.CodestreamSignature.Length;
        var imageAndTileSize = ReadSegment(source, ref cursor);
        if (imageAndTileSize.Length < SizeFixedBytes + SizeComponentBytes)
        {
            throw new InvalidDataException("Truncated JPEG 2000 image size marker.");
        }

        var components = BinaryPrimitives.ReadUInt16BigEndian(imageAndTileSize[ComponentCountOffset..]);
        if (components is 0 or > MaximumCodestreamComponents || imageAndTileSize.Length != SizeFixedBytes + (components * SizeComponentBytes))
        {
            throw new InvalidDataException("Invalid JPEG 2000 component layout.");
        }

        var grid = ReadGrid(imageAndTileSize);
        return new(grid, cursor, components, AllFullPrecision(imageAndTileSize[SizeFixedBytes..]))
        {
            HasNonlinearity = HasCapability(source, Jpeg2000NonlinearityMarker.Capability),
            HasDecorrelation = HasCapability(source, Jpeg2000DecorrelationMarkers.Capability),
        };
    }

    /// <summary>Reads the sample ranges from a bounded SIZ segment (T.800 A.5.1).</summary>
    /// <param name="source">The codestream after SIZ dimensions have been validated.</param>
    /// <param name="precisions">The output with one slot per component.</param>
    /// <exception cref="NotSupportedException">A component is subsampled or needs a wider coefficient path.</exception>
    internal static void ReadFullResolutionPrecisions(ReadOnlySpan<byte> source, Span<Jpeg2000SamplePrecision> precisions)
    {
        var records = ComponentRecords(source);
        for (var component = 0; component < precisions.Length; component++)
        {
            var record = records[(component * SizeComponentBytes)..];
            if (record[1] != 1 || record[SizeComponentBytes - 1] != 1)
            {
                throw new NotSupportedException("Use the JPEG 2000 planar API for subsampled components.");
            }

            precisions[component] = ReadPrecision(record[0], Jpeg2000SamplePrecision.MaximumNativeBits);
        }
    }

    /// <summary>Reads each plane's native sampling and writes the contiguous sample layout (T.800 A.5.1 and B.2).</summary>
    /// <param name="source">The validated codestream.</param>
    /// <param name="reduced">The image bounds after reduction but before component sampling.</param>
    /// <param name="planes">The descriptors in codestream order.</param>
    /// <returns>The total number of output samples.</returns>
    /// <exception cref="InvalidDataException">A component has zero spacing or the planes cannot fit in a single span.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadPlanes(ReadOnlySpan<byte> source, Jpeg2000Bounds reduced, Span<Jpeg2000ComponentPlane> planes) =>
        ReadPlanes(source, reduced, planes, true);

    /// <summary>Reads native component geometry and optionally assigns offsets in one contiguous buffer.</summary>
    /// <param name="source">The validated codestream.</param>
    /// <param name="reduced">The reduced image bounds before component sampling.</param>
    /// <param name="planes">The destination descriptors in codestream order.</param>
    /// <param name="contiguous">Whether all samples must fit in a contiguous buffer.</param>
    /// <returns>The total number of samples if a contiguous buffer was requested, or zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadPlanes(ReadOnlySpan<byte> source, Jpeg2000Bounds reduced, Span<Jpeg2000ComponentPlane> planes, bool contiguous) =>
        ReadPlanes(source, reduced, planes, contiguous, false);

    /// <summary>Reads component descriptors for the selected coefficient workspace.</summary>
    /// <param name="source">The validated codestream.</param>
    /// <param name="reduced">The reduced reference bounds.</param>
    /// <param name="planes">The destination component descriptors.</param>
    /// <param name="contiguous">Whether every plane must fit in the same span.</param>
    /// <param name="wide">Whether to use the 64-bit workspace limits.</param>
    /// <returns>The number of contiguous samples, or zero when no shared buffer was requested.</returns>
    /// <exception cref="InvalidDataException">A component has zero spacing or the requested buffer is too large.</exception>
    internal static int ReadPlanes(ReadOnlySpan<byte> source, Jpeg2000Bounds reduced, Span<Jpeg2000ComponentPlane> planes, bool contiguous, bool wide)
    {
        var sampleLimit = int.MaxValue / (wide ? sizeof(long) : sizeof(int));
        var precisionLimit = wide ? Jpeg2000SamplePrecision.MaximumDeclaredBits : Jpeg2000SamplePrecision.MaximumNativeBits;
        var records = ComponentRecords(source);
        var offset = 0;
        for (var component = 0; component < planes.Length; component++)
        {
            var record = records[(component * SizeComponentBytes)..];
            var horizontal = record[1];
            var vertical = record[SizeComponentBytes - 1];
            if (horizontal == 0 || vertical == 0)
            {
                throw new InvalidDataException("JPEG 2000 sample spacing must be positive on both axes.");
            }

            var bounds = reduced.Sample(horizontal, vertical);
            var size = bounds.Size;
            var area = contiguous ? (long)size.Width * size.Height : 0;
            if (area > sampleLimit - offset)
            {
                throw new InvalidDataException("The JPEG 2000 component planes do not fit in a single buffer.");
            }

            planes[component] = new(size, offset, bounds.Left, bounds.Top, horizontal, vertical, ReadPrecision(record[0], precisionLimit));
            offset += (int)area;
        }

        return offset;
    }

    /// <summary>Gets a native precision descriptor from a validated SIZ record without applying decoder workspace limits.</summary>
    /// <param name="source">The codestream with a complete SIZ marker.</param>
    /// <param name="component">The zero-based component index, already checked against SIZ.</param>
    /// <returns>The original bit depth and sign.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000SamplePrecision GetComponentPrecision(ReadOnlySpan<byte> source, int component) =>
        ReadPrecision(ComponentRecords(source)[component * SizeComponentBytes], Jpeg2000SamplePrecision.MaximumDeclaredBits);

    /// <summary>Gets the sample spacing of a coded component.</summary>
    /// <param name="source">The codestream with a complete SIZ marker.</param>
    /// <param name="component">The validated SIZ component index.</param>
    /// <returns>The positive horizontal and vertical factors.</returns>
    /// <exception cref="InvalidDataException">A sampling factor is zero.</exception>
    internal static ImageSize GetComponentSampling(ReadOnlySpan<byte> source, int component)
    {
        var record = ComponentRecords(source)[(component * SizeComponentBytes)..];
        var sampling = new ImageSize(record[1], record[SizeComponentBytes - 1]);
        return sampling.Width != 0 && sampling.Height != 0 ? sampling : throw new InvalidDataException("JPEG 2000 sample spacing must be positive on both axes.");
    }

    /// <summary>Reads one Part 2 capability from the validated SIZ prefix.</summary>
    /// <param name="source">The complete codestream prefix through SIZ.</param>
    /// <param name="flag">The capability and Part 2 masks.</param>
    /// <returns>Whether the requested Part 2 capability is advertised.</returns>
    internal static bool HasCapability(ReadOnlySpan<byte> source, ushort flag)
    {
        var capabilities = BinaryPrimitives.ReadUInt16BigEndian(source[(Jpeg2000Image.CodestreamSignature.Length + sizeof(ushort))..]);
        return (capabilities & flag) == flag;
    }

    /// <summary>Checks whether any component needs the 64-bit reconstruction path.</summary>
    /// <param name="source">The codestream with a complete SIZ marker.</param>
    /// <param name="layout">The validated SIZ layout.</param>
    /// <param name="token">Cancels inspecting the declared nonlinear output ranges.</param>
    /// <returns>Whether at least one sample range exceeds the ordinary native path.</returns>
    internal static bool NeedsWideSamples(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, CancellationToken token)
    {
        if (layout.HasDecorrelation)
        {
            return true;
        }

        if (layout.IsFullPrecision)
        {
            return layout.HasNonlinearity && Jpeg2000NonlinearPlanes.NeedsWideOutput(source, layout, token);
        }

        for (var component = 0; component < layout.Components; component++)
        {
            if (GetComponentPrecision(source, component).Bits > Jpeg2000SamplePrecision.MaximumNativeBits)
            {
                return true;
            }
        }

        return layout.HasNonlinearity && Jpeg2000NonlinearPlanes.NeedsWideOutput(source, layout, token);
    }

    /// <summary>Finds the optional CRG without imposing entropy-decoder limits on the codestream.</summary>
    /// <param name="source">The full codestream.</param>
    /// <param name="layout">The SIZ component layout.</param>
    /// <param name="token">Cancels scanning the main header.</param>
    /// <returns>The validated registration payload, or an empty span if no CRG is present.</returns>
    /// <exception cref="InvalidDataException">The main header is incomplete or the registration is invalid.</exception>
    internal static ReadOnlySpan<byte> ReadRegistration(ReadOnlySpan<byte> source, scoped in Jpeg2000HeaderLayout layout, CancellationToken token)
    {
        var cursor = layout.Position;
        var registration = 0;
        while (cursor < source.Length)
        {
            token.ThrowIfCancellationRequested();
            var marker = ReadHeaderMarker(source, ref cursor, token);
            if (marker == StartTilePart)
            {
                return registration == 0 ? [] : ReadParameter(source, registration);
            }

            var offset = cursor;
            var payload = ReadSegment(source, ref cursor);
            if (marker == Jpeg2000ComponentRegistrationMarker.Code)
            {
                registration = Jpeg2000ComponentRegistrationMarker.Record(registration, offset, payload.Length, layout.Components);
            }
        }

        throw new InvalidDataException("Missing JPEG 2000 tile-part.");
    }

    /// <summary>Reads the default coding and quantization parameters that precede the first SOT.</summary>
    /// <param name="source">The full codestream.</param>
    /// <param name="layout">The image layout.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>The coding defaults and the position of the first tile-part.</returns>
    /// <exception cref="InvalidDataException">The tile-part or required default parameters are missing.</exception>
    /// <exception cref="NotSupportedException">The component layout or a main header parameter is unsupported.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000HeaderMain ReadMainHeader(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, CancellationToken cancellationToken) =>
        ReadMainHeader(source, layout, false, cancellationToken);

    /// <summary>Reads the main header after optional native sample precision validation.</summary>
    /// <param name="source">The full codestream.</param>
    /// <param name="layout">The image layout.</param>
    /// <param name="validatedPrecision">Whether non-eight-bit component precision has been validated.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>The coding defaults and position of the first tile-part.</returns>
    /// <exception cref="InvalidDataException">A required parameter is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">The component layout or a main header parameter is unsupported.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000HeaderMain ReadMainHeader(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, bool validatedPrecision, CancellationToken cancellationToken) =>
        ReadMainHeader(source, layout, validatedPrecision, default, cancellationToken);

    /// <summary>Reads main parameters using caller-owned storage for large component tables.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The parsed SIZ dimensions and component count.</param>
    /// <param name="validatedPrecision">Whether the caller validates precision and sampling.</param>
    /// <param name="tables">The reusable main and tile marker tables.</param>
    /// <param name="cancellationToken">Cancels traversal of header markers.</param>
    /// <returns>The effective main-header settings.</returns>
    /// <exception cref="InvalidDataException">The main header is not followed by a tile-part.</exception>
    internal static Jpeg2000HeaderMain ReadMainHeader(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderLayout layout,
        bool validatedPrecision,
        in Jpeg2000ComponentTables tables,
        CancellationToken cancellationToken)
    {
        ValidateComponentLayout(layout, validatedPrecision, tables.HasExtended);
        var cursor = layout.Position;
        var defaults = default(Jpeg2000HeaderMarkerOffsets);
        var components = new Jpeg2000ComponentOffsets { Extended = tables.Reset(QuantizationTable, tile: false) };
        var codingOffsets = new Jpeg2000ComponentOffsets { Extended = tables.Reset(CodingTable, tile: false) };
        var shifts = new Jpeg2000RegionShifts { Extended = tables.Reset(RegionTable, tile: false) };
        var registration = 0;
        var packed = 0;
        ushort? capabilities = null;
        while (cursor < source.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = ReadHeaderMarker(source, ref cursor, cancellationToken);
            if (marker == StartTilePart)
            {
                var main = new Jpeg2000HeaderMain(cursor - sizeof(ushort), 0, 0, default, components, shifts)
                { HighThroughputCapabilities = capabilities, ComponentCoding = codingOffsets, PackedPackets = packed };
                return FinishMainHeader(source, defaults, main, layout.Components);
            }

            var lengthAt = cursor;
            var data = ReadSegment(source, ref cursor);
            if (marker == ComponentQuantization)
            {
                components = components.Add(data, lengthAt, layout.Components);
            }
            else if (marker == ComponentCodingMarker)
            {
                codingOffsets = codingOffsets.Add(data, lengthAt, layout.Components);
            }
            else if (marker == RegionOfInterest)
            {
                shifts = shifts.Add(data, layout.Components);
            }
            else if (marker == Jpeg2000ComponentRegistrationMarker.Code)
            {
                registration = Jpeg2000ComponentRegistrationMarker.Record(registration, lengthAt, data.Length, layout.Components);
            }
            else if (marker == Jpeg2000HighThroughputCoding.CapabilitiesMarker)
            {
                capabilities = Jpeg2000HighThroughputCoding.Read(data, capabilities);
            }
            else if (marker == MainPackedPackets)
            {
                packed = RecordPackedStart(packed, data.Length, lengthAt, sizeof(uint));
            }
            else
            {
                defaults = RecordMainMarker(defaults, marker, lengthAt, data.Length, layout);
            }
        }

        throw new InvalidDataException("Missing JPEG 2000 tile-part.");
    }

    /// <summary>Reads a tile-part framed by T.800 A.4.2 and A.4.3.</summary>
    /// <param name="source">The full codestream.</param>
    /// <param name="cursor">The position of SOT, advanced to the next marker on success.</param>
    /// <param name="tileCount">The number of tiles declared in SIZ.</param>
    /// <param name="token">Cancels tile header parsing.</param>
    /// <returns>The tile index and packet location.</returns>
    /// <exception cref="InvalidDataException">The tile-part is incomplete or refers to a nonexistent tile.</exception>
    /// <exception cref="NotSupportedException">The tile-part header contains an unsupported marker.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000HeaderTile ReadTilePart(ReadOnlySpan<byte> source, ref int cursor, int tileCount, CancellationToken token) =>
        ReadTilePart(source, ref cursor, tileCount, source.Length - sizeof(ushort), token);

    /// <summary>Reads a complete tile-part bounded by EOC or an allowed physical end.</summary>
    /// <param name="source">The full codestream.</param>
    /// <param name="cursor">The position of SOT, advanced to the next marker on success.</param>
    /// <param name="tileCount">The number of declared tiles.</param>
    /// <param name="terminal">The first byte beyond the coded tile-parts.</param>
    /// <param name="token">Cancels tile header parsing.</param>
    /// <returns>The tile index and packet location.</returns>
    /// <exception cref="InvalidDataException">The tile-part is invalid or extends beyond the bound.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000HeaderTile ReadTilePart(ReadOnlySpan<byte> source, ref int cursor, int tileCount, int terminal, CancellationToken token) =>
        ReadTilePart(source, ref cursor, tileCount, terminal, false, token);

    /// <summary>Reads a tile-part with a complete header and a possibly abbreviated packet body.</summary>
    /// <param name="source">The complete codestream bytes.</param>
    /// <param name="cursor">The position of SOT, advanced to the next marker or the end of the body.</param>
    /// <param name="tileCount">The number of declared tiles.</param>
    /// <param name="terminal">The bound of all tile-parts.</param>
    /// <param name="physicalEnd">Whether the source is missing its final EOC.</param>
    /// <param name="token">Cancels marker parsing.</param>
    /// <returns>The tile header and available packets.</returns>
    /// <exception cref="InvalidDataException">The tile-part declaration is invalid.</exception>
    internal static Jpeg2000HeaderTile ReadTilePart(ReadOnlySpan<byte> source, ref int cursor, int tileCount, int terminal, bool physicalEnd, CancellationToken token)
    {
        const int TilePartIndex = sizeof(ushort) + sizeof(uint);
        token.ThrowIfCancellationRequested();
        var start = cursor;
        if (ReadMarker(source, ref cursor) != StartTilePart)
        {
            throw new InvalidDataException("Missing JPEG 2000 tile-part marker.");
        }

        var data = ReadSegment(source, ref cursor);
        if (data.Length != StartOfTilePartSize)
        {
            throw new InvalidDataException("Invalid JPEG 2000 tile-part marker.");
        }

        var index = ReadTileIndex(data, tileCount);
        var number = data[TilePartIndex];
        var declared = data[TilePartIndex + 1];
        if (number == byte.MaxValue || (declared != 0 && number >= declared))
        {
            throw new InvalidDataException("Invalid JPEG 2000 tile-part number or count.");
        }

        var size = BinaryPrimitives.ReadUInt32BigEndian(data[sizeof(ushort)..]);
        var abbreviated = physicalEnd && (size == 0 || size > terminal - (long)start);
        var end = abbreviated ? terminal : TilePartEnd(start, terminal, size);
        var offset = ReadTileHeader(source[..end], cursor, number, abbreviated, token, out Jpeg2000HeaderMarkerOffsets overrides, out var packed);
        cursor = end;
        return new(index, offset, end - offset, number, declared, overrides) { PackedPackets = packed, Abbreviated = abbreviated };
    }

    /// <summary>Distinguishes a physically cut-off SOT from an invalid marker.</summary>
    /// <param name="available">The bytes from the next expected marker to physical EOF.</param>
    /// <param name="tileCount">The number of tiles in the reference grid.</param>
    /// <param name="tile">The declared tile index, or -1 if its field is absent.</param>
    /// <returns>Whether the complete SOT marker is physically present.</returns>
    /// <exception cref="InvalidDataException">A present marker or declared size is invalid.</exception>
    internal static bool HasCompleteTileStart(ReadOnlySpan<byte> available, int tileCount, out int tile)
    {
        const byte MarkerPrefix = 0xFF;
        const int LengthOffset = sizeof(ushort);
        const int HeaderBytes = StartOfTilePartSize + LengthOffset + sizeof(ushort);
        const int IndexOffset = LengthOffset + sizeof(ushort);
        const int SizeOffset = IndexOffset + sizeof(ushort);
        tile = -1;
        if (available[0] == MarkerPrefix && available.Length == 1)
        {
            return false;
        }

        if (available.Length < sizeof(ushort) || BinaryPrimitives.ReadUInt16BigEndian(available) != StartTilePart)
        {
            throw new InvalidDataException("Missing JPEG 2000 tile-part marker.");
        }

        if (available.Length >= LengthOffset + sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(available[LengthOffset..]) != StartOfTilePartSize + sizeof(ushort))
        {
            throw new InvalidDataException("Invalid JPEG 2000 tile-part marker.");
        }

        tile = available.Length >= SizeOffset ? ReadTileIndex(available[IndexOffset..], tileCount) : -1;
        if (available.Length < HeaderBytes)
        {
            return false;
        }

        var size = BinaryPrimitives.ReadUInt32BigEndian(available[SizeOffset..]);
        ValidateTilePartSize(size);
        return true;
    }

    /// <summary>Resolves COD, QCD and QCC for one tile using T.800 A.6.1 and A.6.4–5.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="main">The original main-header defaults.</param>
    /// <param name="overrides">The parameter markers from the first tile-part.</param>
    /// <param name="components">The number of components in the tile.</param>
    /// <param name="token">Cancels scanning tile-component markers.</param>
    /// <returns>The coding and quantization to use for all parts of this tile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000HeaderMain ResolveTileDefaults(ReadOnlySpan<byte> source, in Jpeg2000HeaderMain main, Jpeg2000HeaderMarkerOffsets overrides, int components, CancellationToken token) =>
        ResolveTileDefaults(source, main, overrides, components, default, token);

    /// <summary>Resolves the first tile-part parameters using reusable component marker tables.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="main">The effective main-header parameters.</param>
    /// <param name="overrides">The marker locations in the first tile-part.</param>
    /// <param name="components">The number of codestream components.</param>
    /// <param name="tables">The reusable main and tile marker tables.</param>
    /// <param name="token">Cancels marker traversal.</param>
    /// <returns>The effective parameters for this tile.</returns>
    internal static Jpeg2000HeaderMain ResolveTileDefaults(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderMain main,
        Jpeg2000HeaderMarkerOffsets overrides,
        int components,
        in Jpeg2000ComponentTables tables,
        CancellationToken token)
    {
        var coding = overrides.Coding == 0 ? main.Coding : Jpeg2000HighThroughputCoding.Apply(source, main.HighThroughputCapabilities, ReadCoding(source, overrides.Coding, components));
        var quantization = overrides.Quantization == 0
            ? source.Slice(main.QuantizationOffset, main.QuantizationLength)
            : ReadParameter(source, overrides.Quantization);
        var offset = overrides.Quantization == 0 ? main.QuantizationOffset : overrides.Quantization + sizeof(ushort);
        var inherited = overrides.Quantization == 0 ? main.ComponentQuantization : default;
        var tile = overrides.ComponentOffset == 0 ? default : ReadTileComponents(source, overrides.ComponentOffset, components, tables, token);
        var result = main with
        {
            Coding = coding,
            QuantizationOffset = offset,
            QuantizationLength = quantization.Length,
            ComponentQuantization = tile.Quantization.Inherit(inherited),
            ComponentCoding = tile.Coding.Inherit(overrides.Coding == 0 ? main.ComponentCoding : default),
            RegionShifts = tile.Shifts.Inherit(main.RegionShifts),
        };
        ValidateComponentParameters(source, result, components);
        return result;
    }

    /// <summary>Reads the effective tile-component coding style without overriding the tile's progression or transform.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="settings">The tile defaults and COC marker positions.</param>
    /// <param name="component">The component index.</param>
    /// <returns>The settings for packets and wavelet synthesis of this component.</returns>
    /// <exception cref="InvalidDataException">The COC marker sets reserved flags.</exception>
    internal static Jpeg2000HeaderCoding GetComponentCoding(ReadOnlySpan<byte> source, in Jpeg2000HeaderMain settings, int component)
    {
        var offset = settings.ComponentCoding.Get(component);
        if (offset == 0)
        {
            return settings.Coding;
        }

        var indexBytes = settings.ExtendedComponentIndices ? sizeof(ushort) : 1;
        var data = ReadParameter(source, offset)[indexBytes..];
        if (data[0] > ExplicitPrecincts)
        {
            throw new InvalidDataException("Invalid JPEG 2000 Scoc flags.");
        }

        var coding = ReadComponentParameters(data[1..], settings.Coding, data[0] != 0);
        return Jpeg2000HighThroughputCoding.Apply(source, settings.HighThroughputCapabilities, coding);
    }

    /// <summary>Reads a parameter payload whose bounds were validated during header traversal.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="offset">The position of the length field immediately after the marker.</param>
    /// <returns>The parameter payload.</returns>
    internal static ReadOnlySpan<byte> ReadParameter(ReadOnlySpan<byte> source, int offset)
    {
        var length = BinaryPrimitives.ReadUInt16BigEndian(source[offset..]);
        return source[(offset + sizeof(ushort))..(offset + length)];
    }

    /// <summary>Reads a bounded parameter marker during a second pass over a previously validated header.</summary>
    /// <param name="source">The source bounded at the end of the enclosing header.</param>
    /// <param name="cursor">The start of the next marker.</param>
    /// <param name="marker">The marker type, including reserved lengthless markers.</param>
    /// <returns>The bounded parameter payload.</returns>
    internal static ReadOnlySpan<byte> ReadHeaderParameter(ReadOnlySpan<byte> source, ref int cursor, out ushort marker)
    {
        marker = ReadMarker(source, ref cursor);
        return marker is >= FirstReservedMarker and <= LastReservedMarker ? [] : ReadSegment(source, ref cursor);
    }

    /// <summary>Reads the next meaningful header marker, skipping reserved codes without a length field.</summary>
    /// <param name="source">The codestream bounded by its header or tile part.</param>
    /// <param name="cursor">The next unread offset.</param>
    /// <param name="token">Cancels skipping reserved markers.</param>
    /// <returns>The first marker outside the reserved range.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ushort ReadHeaderMarker(ReadOnlySpan<byte> source, ref int cursor, CancellationToken token) =>
        ReadHeaderMarker(source, ref cursor, false, token);

    /// <summary>Reads the bounded payload of a marker segment.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="cursor">The position of the segment's size field.</param>
    /// <returns>The segment payload.</returns>
    /// <exception cref="InvalidDataException">The segment length is invalid.</exception>
    internal static ReadOnlySpan<byte> ReadSegment(ReadOnlySpan<byte> source, scoped ref int cursor)
    {
        if (source.Length - cursor < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JPEG 2000 marker segment.");
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]);
        if (length < sizeof(ushort) || length > source.Length - cursor)
        {
            throw new InvalidDataException("Invalid JPEG 2000 marker segment length.");
        }

        var data = source.Slice(cursor + sizeof(ushort), length - sizeof(ushort));
        cursor += length;
        return data;
    }

    /// <summary>Requires the EOC delimiter directly after the final tile-part (T.800 A.4.4).</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="cursor">The first byte after the final tile-part.</param>
    /// <exception cref="InvalidDataException">The codestream does not end at EOC.</exception>
    internal static void ValidateEnd(ReadOnlySpan<byte> source, int cursor)
    {
        if (cursor != source.Length - sizeof(ushort) || ReadMarker(source, ref cursor) != EndCodestream)
        {
            throw new InvalidDataException("The JPEG 2000 end-of-codestream marker is missing or misplaced.");
        }
    }

    /// <summary>Checks whether the physical codestream ends with a complete EOC marker.</summary>
    /// <param name="source">The encoded codestream.</param>
    /// <returns>Whether a complete EOC marker is present at the end.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool HasEndMarker(ReadOnlySpan<byte> source) => source.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(source[^sizeof(ushort)..]) == EndCodestream;

    /// <summary>Checks that the component layout fits the native or RGBA output path.</summary>
    /// <param name="layout">The size and sample layout read from SIZ.</param>
    /// <param name="validatedPrecision">Whether the caller has validated native sample precision.</param>
    /// <param name="extendedTables">Whether the caller supplied workspace for more than 32 components.</param>
    /// <exception cref="NotSupportedException">The component layout does not fit the selected path.</exception>
    private static void ValidateComponentLayout(in Jpeg2000HeaderLayout layout, bool validatedPrecision, bool extendedTables)
    {
        if (validatedPrecision)
        {
            if (layout.Components > MaximumNativeComponents && !extendedTables)
            {
                throw new NotSupportedException("Native JPEG 2000 supports up to 32 components.");
            }

            return;
        }

        if (layout.Components > MaximumComponents || !layout.IsFullPrecision)
        {
            throw new NotSupportedException("JPEG 2000 requires one to four unsigned 8-bit components without subsampling.");
        }
    }

    /// <summary>Locates the interleaved precision and sampling triplets in SIZ.</summary>
    /// <param name="source">The validated codestream.</param>
    /// <returns>The SIZ records followed by the rest of the stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlySpan<byte> ComponentRecords(ReadOnlySpan<byte> source) =>
        source[(Jpeg2000Image.CodestreamSignature.Length + sizeof(ushort) + SizeFixedBytes)..];

    /// <summary>Gets Csiz from the already validated SIZ segment.</summary>
    /// <param name="source">The codestream starting with SOC and SIZ.</param>
    /// <returns>The declared component count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ComponentCount(ReadOnlySpan<byte> source) => BinaryPrimitives.ReadUInt16BigEndian(source[(Jpeg2000Image.CodestreamSignature.Length + SizeFixedBytes)..]);

    /// <summary>Reads the encoded signedness and bit depth supported by the coefficient workspace.</summary>
    /// <param name="value">The Ssiz field.</param>
    /// <param name="limit">The sample precision supported by the selected path.</param>
    /// <returns>The sample range.</returns>
    /// <exception cref="NotSupportedException">The component is too wide for the coefficient path.</exception>
    /// <exception cref="InvalidDataException">The SIZ descriptor has a reserved sample precision.</exception>
    private static Jpeg2000SamplePrecision ReadPrecision(byte value, int limit)
    {
        var precision = Jpeg2000SamplePrecision.Read(value);
        if (precision.Bits > Jpeg2000SamplePrecision.MaximumDeclaredBits)
        {
            throw new InvalidDataException("The JPEG 2000 component uses a reserved precision.");
        }

        return precision.Bits <= limit
            ? precision
            : throw new NotSupportedException("The JPEG 2000 component needs the wide native sample decoder.");
    }

    /// <summary>Checks that a tile-part names a tile in the image grid.</summary>
    /// <param name="data">The SOT bytes beginning at Isot.</param>
    /// <param name="tileCount">The number of declared tiles.</param>
    /// <returns>The tile index.</returns>
    /// <exception cref="InvalidDataException">The index is outside the reference grid.</exception>
    private static ushort ReadTileIndex(ReadOnlySpan<byte> data, int tileCount)
    {
        var index = BinaryPrimitives.ReadUInt16BigEndian(data);
        return index < tileCount ? index : throw new InvalidDataException("The JPEG 2000 tile index is outside the reference grid.");
    }

    /// <summary>Resolves Psot to a range end, allowing zero only for a part ending at EOC (T.800 A.4.2).</summary>
    /// <param name="start">The position of SOT.</param>
    /// <param name="terminal">The position reserved for EOC.</param>
    /// <param name="size">The declared part length, including its headers.</param>
    /// <returns>The first byte after the tile-part.</returns>
    /// <exception cref="InvalidDataException">The part cannot fit in the codestream.</exception>
    private static int TilePartEnd(int start, int terminal, uint size)
    {
        if (size == 0)
        {
            return terminal;
        }

        ValidateTilePartSize(size);
        return size <= terminal - (long)start
            ? start + (int)size
            : throw new InvalidDataException("Invalid JPEG 2000 tile-part length.");
    }

    /// <summary>Rejects nonzero Psot values that cannot hold SOT and SOD.</summary>
    /// <param name="size">The declared tile-part size.</param>
    /// <exception cref="InvalidDataException">The tile-part size is shorter than its headers.</exception>
    private static void ValidateTilePartSize(uint size)
    {
        if (size != 0 && size < MinimumTilePartBytes)
        {
            throw new InvalidDataException("Invalid JPEG 2000 tile-part length.");
        }
    }

    /// <summary>Records the supported main header default markers.</summary>
    /// <param name="defaults">The parameter locations collected so far.</param>
    /// <param name="marker">The marker code.</param>
    /// <param name="offset">The marker length-field position.</param>
    /// <param name="length">The marker payload length.</param>
    /// <param name="layout">The component count and capabilities from SIZ.</param>
    /// <returns>The updated parameter locations.</returns>
    /// <exception cref="InvalidDataException">An optional packet length index lacks its header.</exception>
    /// <exception cref="NotSupportedException">The marker is unimplemented in the main header.</exception>
    private static Jpeg2000HeaderMarkerOffsets RecordMainMarker(Jpeg2000HeaderMarkerOffsets defaults, ushort marker, int offset, int length, in Jpeg2000HeaderLayout layout) => marker switch
    {
        CodingStyle or Quantization => RecordDefault(defaults, marker, offset),
        ProgressionChange => RecordProgression(defaults, offset, length, layout.Components),
        TileLengths when length < sizeof(ushort) => throw new InvalidDataException("Truncated JPEG 2000 tile-part lengths index."),
        MainPacketLengths when length == 0 => throw new InvalidDataException("Truncated JPEG 2000 packet lengths index."),
        Jpeg2000HighThroughputCoding.ProfilesMarker when length == 0 || (length & 1) != 0 => throw new InvalidDataException("Invalid JPEG 2000 corresponding profiles marker."),
        Comment or TileLengths or MainPacketLengths or Jpeg2000HighThroughputCoding.ProfilesMarker => defaults,
        _ => RecordMainExtension(defaults, marker, layout),
    };

    /// <summary>Checks that a Part 2 main-header marker is advertised by SIZ.</summary>
    /// <param name="defaults">The parameter locations collected so far.</param>
    /// <param name="marker">The marker code.</param>
    /// <param name="layout">The capabilities from SIZ.</param>
    /// <returns>The unchanged parameter locations.</returns>
    /// <exception cref="InvalidDataException">The marker's capability is not advertised.</exception>
    /// <exception cref="NotSupportedException">The marker is unimplemented in the main header.</exception>
    private static Jpeg2000HeaderMarkerOffsets RecordMainExtension(Jpeg2000HeaderMarkerOffsets defaults, ushort marker, in Jpeg2000HeaderLayout layout) => marker switch
    {
        Jpeg2000NonlinearityMarker.Code when layout.HasNonlinearity => defaults,
        Jpeg2000NonlinearityMarker.Code => throw new InvalidDataException("JPEG 2000 nonlinear transform markers require the Part 2 capability in SIZ."),
        Jpeg2000DecorrelationMarkers.Depths or Jpeg2000DecorrelationMarkers.Array or Jpeg2000DecorrelationMarkers.Collection or Jpeg2000DecorrelationMarkers.Ordering
            => layout.HasDecorrelation
                ? defaults
                : throw new InvalidDataException("JPEG 2000 component transform markers require the Part 2 capability in SIZ."),
        _ => throw new NotSupportedException("The JPEG 2000 main-header marker is unsupported."),
    };

    /// <summary>Records a unique COD or QCD marker at the current scope.</summary>
    /// <param name="defaults">The markers seen at this scope.</param>
    /// <param name="marker">COD or QCD.</param>
    /// <param name="offset">The marker length-field position.</param>
    /// <returns>The updated marker offsets.</returns>
    /// <exception cref="InvalidDataException">The scope already contains this marker.</exception>
    private static Jpeg2000HeaderMarkerOffsets RecordDefault(Jpeg2000HeaderMarkerOffsets defaults, ushort marker, int offset)
    {
        var seen = marker == CodingStyle ? defaults.Coding : defaults.Quantization;
        if (seen != 0)
        {
            throw new InvalidDataException("Duplicate JPEG 2000 coding or quantization default.");
        }

        return marker == CodingStyle ? defaults with { Coding = offset } : defaults with { Quantization = offset };
    }

    /// <summary>Locates the sole POC marker permitted in a header (T.800 A.6.6).</summary>
    /// <param name="markers">The offsets already recorded in this header.</param>
    /// <param name="offset">The POC length-field position.</param>
    /// <param name="length">The POC payload size.</param>
    /// <param name="components">The number of components declared in SIZ.</param>
    /// <returns>The offsets with the progression marker included.</returns>
    /// <exception cref="InvalidDataException">The marker is duplicated or does not contain complete progression volumes.</exception>
    private static Jpeg2000HeaderMarkerOffsets RecordProgression(Jpeg2000HeaderMarkerOffsets markers, int offset, int length, int components) =>
        markers.Progression == 0 && length != 0 && length % Jpeg2000ProgressionVolumes.RecordBytes(components) == 0
            ? markers with { Progression = offset }
            : throw new InvalidDataException("Invalid or duplicate JPEG 2000 POC marker.");

    /// <summary>Reads the reference grid and validates the tile partition in T.800 A.5.1.</summary>
    /// <param name="sizeMarker">The SIZ marker payload.</param>
    /// <returns>The image and tile grid.</returns>
    /// <exception cref="InvalidDataException">The grid dimensions or tile partition are invalid.</exception>
    private static Jpeg2000TileGrid ReadGrid(ReadOnlySpan<byte> sizeMarker)
    {
        const int LeftIndex = 2;
        const int TopIndex = 3;
        const int TileWidth = 4;
        const int TileHeight = 5;
        const int TileLeft = 6;
        const int TileTop = 7;
        var x = ReadCoordinate(sizeMarker, 0);
        var y = ReadCoordinate(sizeMarker, 1);
        var left = ReadCoordinate(sizeMarker, LeftIndex);
        var top = ReadCoordinate(sizeMarker, TopIndex);
        if (x <= left || y <= top || x - left > int.MaxValue || y - top > int.MaxValue)
        {
            throw new InvalidDataException("Invalid JPEG 2000 image bounds.");
        }

        return Jpeg2000TileGrid.Create(
            new(left, top, x, y),
            ReadCoordinate(sizeMarker, TileLeft),
            ReadCoordinate(sizeMarker, TileTop),
            ReadCoordinate(sizeMarker, TileWidth),
            ReadCoordinate(sizeMarker, TileHeight));
    }

    /// <summary>Tests the component records for eight unsigned bits and unit sampling.</summary>
    /// <param name="records">The component records from SIZ.</param>
    /// <returns>Whether every component uses the supported sample layout.</returns>
    private static bool AllFullPrecision(ReadOnlySpan<byte> records)
    {
        ReadOnlySpan<byte> supported = [0x07, 0x01, 0x01];
        for (var index = 0; index < records.Length; index += supported.Length)
        {
            if (!records.Slice(index, supported.Length).SequenceEqual(supported))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads one reference-grid coordinate from SIZ.</summary>
    /// <param name="segment">The marker payload.</param>
    /// <param name="index">The zero-based coordinate index.</param>
    /// <returns>The coordinate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadCoordinate(ReadOnlySpan<byte> segment, int index) =>
        BinaryPrimitives.ReadUInt32BigEndian(segment[(sizeof(ushort) + (index * sizeof(uint)))..]);

    /// <summary>Reads COD's code-block dimensions, colours, wavelet and precinct sizes (T.800 A.6.1).</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="offset">The COD length-field position.</param>
    /// <param name="components">The number of image components.</param>
    /// <returns>The default coding parameters.</returns>
    /// <exception cref="InvalidDataException">The coding style payload is invalid.</exception>
    /// <exception cref="NotSupportedException">A required coding mode is unavailable.</exception>
    private static Jpeg2000HeaderCoding ReadCoding(ReadOnlySpan<byte> source, int offset, int components)
    {
        const int TransformIndex = 4;
        const byte ArrayTransform = 2;
        var data = ReadParameter(source, offset);
        if (data.Length < CodingPrefixLength)
        {
            throw new InvalidDataException("Truncated JPEG 2000 coding style marker.");
        }

        var transform = data[TransformIndex];
        var layers = BinaryPrimitives.ReadUInt16BigEndian(data[LayersIndex..]);
        if (layers == 0)
        {
            throw new InvalidDataException("JPEG 2000 must declare at least one quality layer.");
        }

        var arrayTransform = transform == ArrayTransform && HasCapability(source, Jpeg2000DecorrelationMarkers.Capability);
        if (!IsSupportedCoding(data, transform, components, arrayTransform))
        {
            throw new NotSupportedException("JPEG 2000 requires a Part 1 coding style and progression order with inline packet headers.");
        }

        var markers = (Jpeg2000PacketMarkers)data[0] & PacketMarkers;
        var tile = new Jpeg2000HeaderCoding(0, transform == 1, 0, default, false, data[1], layers, markers, default) { ArrayTransform = arrayTransform };
        return ReadComponentParameters(data[CodingPrefixLength..], tile, (data[0] & ExplicitPrecincts) != 0);
    }

    /// <summary>Reads the SPcod or SPcoc fields shared by both segment types (T.800 A.6.1–2).</summary>
    /// <param name="data">The coding parameters starting with the decomposition count.</param>
    /// <param name="tile">The progression, number of layers and component transform from COD.</param>
    /// <param name="explicitPrecincts">Whether precinct exponents follow the fixed fields.</param>
    /// <returns>The coding settings with the per-component fields filled in.</returns>
    /// <exception cref="InvalidDataException">The coding parameters are truncated or the code-block size is invalid.</exception>
    /// <exception cref="NotSupportedException">The wavelet, decomposition count or block style is not supported.</exception>
    private static Jpeg2000HeaderCoding ReadComponentParameters(ReadOnlySpan<byte> data, in Jpeg2000HeaderCoding tile, bool explicitPrecincts)
    {
        const int BlockHeight = 2;
        const int MaximumExponent = 10;
        const int MaximumExponentSum = 12;
        const int FixedLength = WaveletIndex + 1;
        if (data.Length < FixedLength)
        {
            throw new InvalidDataException("Truncated JPEG 2000 component coding parameters.");
        }

        var levels = data[0];
        if (levels > MaximumDecodedLevels || data[WaveletIndex] > 1 || !Jpeg2000HighThroughputCoding.IsSupportedStyle(data[StyleField]))
        {
            throw new NotSupportedException("JPEG 2000 requires Part 1 wavelet and decomposition parameters and a supported block style.");
        }

        var logWidth = data[1] + MinimumBlockExponent;
        var logHeight = data[BlockHeight] + MinimumBlockExponent;
        if (logWidth > MaximumExponent || logHeight > MaximumExponent || logWidth + logHeight > MaximumExponentSum)
        {
            throw new InvalidDataException("Invalid JPEG 2000 code-block dimensions.");
        }

        return tile with
        {
            Levels = levels,
            BlockOptions = data[StyleField],
            BlockSize = new(1 << logWidth, 1 << logHeight),
            Irreversible = data[WaveletIndex] == 0,
            Precincts = Jpeg2000PrecinctSizes.Read(data[FixedLength..], levels, explicitPrecincts),
        };
    }

    /// <summary>Tests the tile-wide progression and transform fields in COD.</summary>
    /// <param name="data">The COD payload.</param>
    /// <param name="transform">The multi-component transform flag.</param>
    /// <param name="components">The image component count.</param>
    /// <param name="arrayTransform">Whether COD selects advertised Annex J array decorrelation.</param>
    /// <returns>Whether the COD parameters belong to this implementation.</returns>
    private static bool IsSupportedCoding(ReadOnlySpan<byte> data, byte transform, int components, bool arrayTransform) =>
        data[0] <= (ExplicitPrecincts | (int)PacketMarkers)
        && data[1] <= (int)Jpeg2000Progression.ComponentPositionResolutionLayer
        && (arrayTransform || transform == 0 || (transform == 1 && components >= ColorComponents));

    /// <summary>Locates SOD and records settings allowed only in the first tile-part (T.800 A.6.1 and A.6.4–5).</summary>
    /// <param name="source">The codestream up to the end of the tile-part.</param>
    /// <param name="cursor">The first marker after SOT.</param>
    /// <param name="part">The tile-part ordinal within its tile.</param>
    /// <param name="abbreviated">Whether the header can end at physical EOF.</param>
    /// <param name="token">Cancels tile-header parsing.</param>
    /// <param name="overrides">The optional coding and quantization marker positions.</param>
    /// <param name="packed">The first PPT marker position, or zero if absent.</param>
    /// <returns>The start of packet data.</returns>
    /// <exception cref="EndOfStreamException">The abbreviated part ends before SOD.</exception>
    private static int ReadTileHeader(ReadOnlySpan<byte> source, int cursor, byte part, bool abbreviated, CancellationToken token, out Jpeg2000HeaderMarkerOffsets overrides, out int packed)
    {
        overrides = default;
        packed = 0;
        var marker = ReadHeaderMarker(source, ref cursor, abbreviated, token);
        while (marker != StartData)
        {
            token.ThrowIfCancellationRequested();
            var lengthAt = cursor;
            if (abbreviated && (source.Length - cursor < sizeof(ushort) || BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]) > source.Length - cursor))
            {
                throw new EndOfStreamException("The embedded JPEG 2000 tile header ends inside a marker segment.");
            }

            var segment = ReadSegment(source, ref cursor);
            if (marker == TilePackedPackets)
            {
                packed = RecordPackedStart(packed, segment.Length, lengthAt, 1);
            }
            else
            {
                overrides = RecordTileOverride(source, overrides, new(marker, lengthAt, segment.Length), part);
            }

            marker = ReadHeaderMarker(source, ref cursor, abbreviated, token);
        }

        return cursor;
    }

    /// <summary>Reads the required COD and QCD settings after locating the rest of the main header.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="defaults">The locations of the required marker segments.</param>
    /// <param name="main">The main-header markers already collected.</param>
    /// <param name="components">The image component count.</param>
    /// <returns>The validated main header and its effective defaults.</returns>
    /// <exception cref="InvalidDataException">Either required marker is missing.</exception>
    private static Jpeg2000HeaderMain FinishMainHeader(ReadOnlySpan<byte> source, Jpeg2000HeaderMarkerOffsets defaults, in Jpeg2000HeaderMain main, int components)
    {
        if (defaults.Coding == 0 || defaults.Quantization == 0)
        {
            throw new InvalidDataException("Missing JPEG 2000 coding or quantization defaults.");
        }

        var coding = Jpeg2000HighThroughputCoding.Apply(source, main.HighThroughputCapabilities, ReadCoding(source, defaults.Coding, components));
        var quantization = ReadParameter(source, defaults.Quantization);
        var completed = main with
        {
            Coding = coding,
            QuantizationOffset = defaults.Quantization + sizeof(ushort),
            QuantizationLength = quantization.Length,
            Progression = defaults.Progression,
            ExtendedComponentIndices = Jpeg2000ComponentTables.IndexBytes(components) != 1,
        };
        ValidateComponentParameters(source, completed, components);
        return completed;
    }

    /// <summary>Records the first packed header marker after checking the minimum payload length.</summary>
    /// <param name="previous">The first packed marker, or zero when none was seen.</param>
    /// <param name="length">The payload length, including the segment index byte.</param>
    /// <param name="offset">The length-field offset.</param>
    /// <param name="minimum">The minimum payload length after the index byte.</param>
    /// <returns>The position of the earliest packed marker.</returns>
    /// <exception cref="InvalidDataException">The marker is too short.</exception>
    private static int RecordPackedStart(int previous, int length, int offset, int minimum)
    {
        if (length <= minimum)
        {
            throw new InvalidDataException("Truncated JPEG 2000 packed packet header marker.");
        }

        return previous == 0 ? offset - sizeof(ushort) : previous;
    }

    /// <summary>Accepts first-part COD, QCD and QCC and skips bounded COM and PLT markers.</summary>
    /// <param name="overrides">The settings collected for this tile.</param>
    /// <param name="marker">The marker code.</param>
    /// <param name="offset">The segment length-field position.</param>
    /// <param name="length">The segment payload length.</param>
    /// <param name="part">The tile-part ordinal within its tile.</param>
    /// <returns>The updated marker offsets.</returns>
    /// <exception cref="InvalidDataException">The marker is truncated or occurs in a continuation part.</exception>
    /// <exception cref="NotSupportedException">The marker is unsupported in a tile-part header.</exception>
    private static Jpeg2000HeaderMarkerOffsets RecordTileMarker(Jpeg2000HeaderMarkerOffsets overrides, ushort marker, int offset, int length, byte part) => marker switch
    {
        CodingStyle or Quantization when part == 0 => RecordDefault(overrides, marker, offset),
        ComponentCodingMarker or ComponentQuantization or RegionOfInterest => RecordTileComponent(overrides, offset, part),
        CodingStyle or Quantization => throw new InvalidDataException("JPEG 2000 coding and quantization defaults must be in the first tile-part."),
        Jpeg2000ComponentRegistrationMarker.Code => throw new InvalidDataException("JPEG 2000 component registration must be in the main header."),
        Jpeg2000DecorrelationMarkers.Depths => throw new InvalidDataException("JPEG 2000 reconstructed precision must be in the main header."),
        TilePacketLengths when length == 0 => throw new InvalidDataException("Truncated JPEG 2000 packet lengths index."),
        Comment or TilePacketLengths => overrides,
        _ => throw new NotSupportedException("The JPEG 2000 tile-header marker is unsupported."),
    };

    /// <summary>Records the first component override in a tile's first header (T.800 A.6.2 and A.6.5).</summary>
    /// <param name="overrides">The marker positions already seen.</param>
    /// <param name="offset">The length field of the current marker.</param>
    /// <param name="part">The tile-part number.</param>
    /// <returns>The marker positions including the first component override.</returns>
    /// <exception cref="InvalidDataException">A component override is outside the first tile-part.</exception>
    private static Jpeg2000HeaderMarkerOffsets RecordTileComponent(Jpeg2000HeaderMarkerOffsets overrides, int offset, byte part)
    {
        if (part != 0)
        {
            throw new InvalidDataException("JPEG 2000 component overrides must be in the first tile-part.");
        }

        return overrides.ComponentOffset == 0 ? overrides with { ComponentOffset = offset - sizeof(ushort) } : overrides;
    }

    /// <summary>Locates the first nonlinear marker in a tile's first header.</summary>
    /// <param name="overrides">The marker positions already seen.</param>
    /// <param name="offset">The marker length-field position.</param>
    /// <param name="part">The tile-part number.</param>
    /// <returns>The updated marker positions.</returns>
    /// <exception cref="InvalidDataException">The transform is outside the first tile-part.</exception>
    private static Jpeg2000HeaderMarkerOffsets RecordTileNonlinearity(Jpeg2000HeaderMarkerOffsets overrides, int offset, byte part) => part == 0
        ? overrides with { Nonlinearity = overrides.Nonlinearity == 0 ? offset - sizeof(ushort) : overrides.Nonlinearity }
        : throw new InvalidDataException("JPEG 2000 nonlinear tile transforms must be in the first tile-part.");

    /// <summary>Records one tile-part marker other than PPT.</summary>
    /// <param name="source">The codestream through the current tile-part.</param>
    /// <param name="overrides">The parameter positions already collected.</param>
    /// <param name="segment">The marker code, length-field offset and payload length.</param>
    /// <param name="part">The tile-part ordinal.</param>
    /// <returns>The updated parameter positions.</returns>
    private static Jpeg2000HeaderMarkerOffsets RecordTileOverride(ReadOnlySpan<byte> source, Jpeg2000HeaderMarkerOffsets overrides, Jpeg2000HeaderSegment segment, byte part)
    {
        var (marker, lengthAt, length) = segment;
        switch (marker)
        {
            case Jpeg2000NonlinearityMarker.Code:
            {
                ValidateNonlinearityFlag(HasCapability(source, Jpeg2000NonlinearityMarker.Capability));
                return RecordTileNonlinearity(overrides, lengthAt, part);
            }

            case Jpeg2000DecorrelationMarkers.Array or Jpeg2000DecorrelationMarkers.Collection or Jpeg2000DecorrelationMarkers.Ordering:
            {
                return RecordTileDecorrelation(source, overrides, lengthAt, part);
            }

            case ProgressionChange:
            {
                return RecordProgression(overrides, lengthAt, length, ComponentCount(source));
            }

            default:
            {
                return RecordTileMarker(overrides, marker, lengthAt, length, part);
            }
        }
    }

    /// <summary>Requires a nonlinear transform marker to be advertised by SIZ.</summary>
    /// <param name="present">Whether the Part 2 capability is present.</param>
    /// <exception cref="InvalidDataException">SIZ does not advertise Annex K.</exception>
    private static void ValidateNonlinearityFlag(bool present)
    {
        if (!present)
        {
            throw new InvalidDataException("JPEG 2000 nonlinear transform markers require the Part 2 capability in SIZ.");
        }
    }

    /// <summary>Locates the tile transform scope and checks the capability and tile-part ordinal.</summary>
    /// <param name="source">The codestream through the current tile-part.</param>
    /// <param name="overrides">The parameter positions already collected.</param>
    /// <param name="offset">The current marker's length-field offset.</param>
    /// <param name="part">The tile-part ordinal.</param>
    /// <returns>The same overrides with the first transform marker recorded.</returns>
    /// <exception cref="InvalidDataException">This marker is not allowed in the current header.</exception>
    private static Jpeg2000HeaderMarkerOffsets RecordTileDecorrelation(ReadOnlySpan<byte> source, Jpeg2000HeaderMarkerOffsets overrides, int offset, byte part) =>
        part == 0 && HasCapability(source, Jpeg2000DecorrelationMarkers.Capability)
            ? overrides with { Decorrelation = overrides.Decorrelation == 0 ? offset - sizeof(ushort) : overrides.Decorrelation }
            : throw new InvalidDataException("JPEG 2000 component transform markers require the Part 2 capability and the first tile-part.");

    /// <summary>Reads the component markers only when the first tile-part contains COC, QCC or RGN.</summary>
    /// <param name="source">The codestream containing the bounded first header.</param>
    /// <param name="cursor">The first component marker in this tile.</param>
    /// <param name="components">The number of components from SIZ.</param>
    /// <param name="tables">The reusable main and tile marker tables.</param>
    /// <param name="token">Cancels marker traversal.</param>
    /// <returns>The tile's local coding, quantization and ROI settings.</returns>
    private static TileComponents ReadTileComponents(ReadOnlySpan<byte> source, int cursor, int components, in Jpeg2000ComponentTables tables, CancellationToken token)
    {
        var result = new Jpeg2000ComponentOffsets { Extended = tables.Reset(QuantizationTable, tile: true) };
        var coding = new Jpeg2000ComponentOffsets { Extended = tables.Reset(CodingTable, tile: true) };
        var shifts = new Jpeg2000RegionShifts { Extended = tables.Reset(RegionTable, tile: true) };
        for (var marker = ReadHeaderMarker(source, ref cursor, token); marker != StartData; marker = ReadHeaderMarker(source, ref cursor, token))
        {
            token.ThrowIfCancellationRequested();
            var offset = cursor;
            var segment = ReadSegment(source, ref cursor);
            if (marker == ComponentQuantization)
            {
                result = result.Add(segment, offset, components);
            }
            else if (marker == ComponentCodingMarker)
            {
                coding = coding.Add(segment, offset, components);
            }
            else if (marker == RegionOfInterest)
            {
                shifts = shifts.Add(segment, components);
            }
        }

        return new(result, coding, shifts);
    }

    /// <summary>Validates the quantization steps used by tile-components with COC or QCC overrides.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="settings">The effective tile and component settings.</param>
    /// <param name="components">The number of components from SIZ.</param>
    private static void ValidateComponentParameters(ReadOnlySpan<byte> source, in Jpeg2000HeaderMain settings, int components)
    {
        var defaultSteps = source.Slice(settings.QuantizationOffset, settings.QuantizationLength);
        if (settings.ComponentCoding.IsEmpty && settings.ComponentQuantization.IsEmpty)
        {
            Jpeg2000Quantization.Validate(defaultSteps, settings.Coding);
            return;
        }

        // QCC can replace QCD for every component, so only the selected quantizer must match the wavelet.
        Jpeg2000Quantization.ValidateSyntax(defaultSteps);
        var quantization = new Jpeg2000QuantizationSet(source, settings);
        for (var component = 0; component < components; component++)
        {
            Jpeg2000Quantization.Validate(quantization.Get(component), GetComponentCoding(source, settings, component));
        }
    }

    /// <summary>Reads a header marker, distinguishing physical truncation from an invalid marker code.</summary>
    /// <param name="source">The codestream up to the header's physical bound.</param>
    /// <param name="cursor">The current position in the header.</param>
    /// <param name="abbreviated">Whether to distinguish a short final marker.</param>
    /// <param name="token">Cancels skipping reserved markers.</param>
    /// <returns>The first marker outside the reserved range.</returns>
    /// <exception cref="EndOfStreamException">A marker is absent or ends after its first byte.</exception>
    private static ushort ReadHeaderMarker(ReadOnlySpan<byte> source, ref int cursor, bool abbreviated, CancellationToken token)
    {
        while (true)
        {
            if (abbreviated && (cursor == source.Length || (source.Length - cursor == 1 && source[cursor] == byte.MaxValue)))
            {
                throw new EndOfStreamException("The embedded JPEG 2000 tile header ends before a complete marker.");
            }

            var marker = ReadMarker(source, ref cursor);
            if (marker is < FirstReservedMarker or > LastReservedMarker)
            {
                return marker;
            }

            token.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Reads a big-endian JPEG 2000 marker.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="cursor">The next unread offset.</param>
    /// <returns>The marker code.</returns>
    /// <exception cref="InvalidDataException">The marker is truncated or malformed.</exception>
    private static ushort ReadMarker(ReadOnlySpan<byte> source, ref int cursor)
    {
        if (source.Length - cursor < sizeof(ushort) || source[cursor] != 0xFF)
        {
            throw new InvalidDataException("Invalid JPEG 2000 marker.");
        }

        var marker = BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]);
        cursor += sizeof(ushort);
        return marker;
    }

    /// <summary>The quantization and region markers declared for an individual tile.</summary>
    /// <param name="Quantization">Component-specific quantization markers.</param>
    /// <param name="Coding">Component-specific coding style markers.</param>
    /// <param name="Shifts">Component-specific regions of interest.</param>
    private readonly record struct TileComponents(Jpeg2000ComponentOffsets Quantization, Jpeg2000ComponentOffsets Coding, Jpeg2000RegionShifts Shifts);
}
