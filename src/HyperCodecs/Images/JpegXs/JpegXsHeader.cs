// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.JpegXs;

/// <summary>Reads JPEG XS codestream marker segments.</summary>
internal static class JpegXsHeader
{
    /// <summary>The end of codestream marker.</summary>
    internal const ushort End = 0xFF11;

    /// <summary>The slice header marker.</summary>
    internal const ushort Slice = 0xFF20;

    /// <summary>The maximum horizontal wavelet decomposition count.</summary>
    internal const int MaximumHorizontal = 5;

    /// <summary>The maximum vertical wavelet decomposition count.</summary>
    internal const int MaximumVertical = 2;

    /// <summary>The component precision and sampling pair size.</summary>
    internal const int PairSize = 2;

    /// <summary>The codestream signature.</summary>
    private const ushort Start = 0xFF10;

    /// <summary>The capabilities marker.</summary>
    private const ushort Capabilities = 0xFF50;

    /// <summary>The picture header marker.</summary>
    private const ushort Picture = 0xFF12;

    /// <summary>The component table marker.</summary>
    private const ushort Components = 0xFF13;

    /// <summary>The weights table marker.</summary>
    private const ushort Weights = 0xFF14;

    /// <summary>The comment marker.</summary>
    private const ushort Comment = 0xFF15;

    /// <summary>The first optional coding marker.</summary>
    private const ushort Nonlinearity = 0xFF16;

    /// <summary>The last optional coding marker.</summary>
    private const ushort Registration = 0xFF19;

    /// <summary>The picture header payload size.</summary>
    private const int PictureBytes = 24;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits in a nibble.</summary>
    private const int NibbleBits = 4;

    /// <summary>The number of bits in a two-byte word.</summary>
    private const int WordBits = 16;

    /// <summary>The number of bits in a four-byte word.</summary>
    private const int LengthBits = 32;

    /// <summary>The required coefficient group size.</summary>
    private const int CoefficientGroupSize = 4;

    /// <summary>The required significance group size.</summary>
    private const int SignificanceGroupSize = 8;

    /// <summary>The maximum component count.</summary>
    private const int MaximumComponents = 8;

    /// <summary>The Bayer component transform identifier.</summary>
    private const int BayerTransform = 3;

    /// <summary>Checks for the JPEG XS codestream signature.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the signature matches.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(source) == Start;

    /// <summary>Reads the picture and table markers preceding the first slice.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The picture and table locations.</returns>
    internal static JpegXsLayout Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var position = 0;
        RequireMarker(source, ref position, Start);
        RequireMarker(source, ref position, Capabilities);
        _ = ReadSegment(source, ref position);
        RequireMarker(source, ref position, Picture);
        var picture = ReadPicture(ReadSegment(source, ref position));
        var tables = ReadTables(source, picture.Components, ref position, cancellationToken);
        return new(picture, tables, position);
    }

    /// <summary>Reads the required segment marker.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="position">The byte offset.</param>
    /// <param name="expected">The expected marker.</param>
    /// <exception cref="InvalidDataException">The marker does not match.</exception>
    internal static void RequireMarker(ReadOnlySpan<byte> source, ref int position, ushort expected)
    {
        if (ReadMarker(source, position) != expected)
        {
            throw new InvalidDataException("Unexpected JPEG XS marker.");
        }

        position += sizeof(ushort);
    }

    /// <summary>Consumes a length-delimited marker body.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="position">The byte offset of the length field.</param>
    /// <returns>The marker body.</returns>
    /// <exception cref="InvalidDataException">The segment exceeds the codestream bounds.</exception>
    internal static ReadOnlySpan<byte> ReadSegment(ReadOnlySpan<byte> source, scoped ref int position)
    {
        var length = ReadMarker(source, position);
        if (length < sizeof(ushort) || length > source.Length - position)
        {
            throw new InvalidDataException("Invalid JPEG XS marker length.");
        }

        var segment = source.Slice(position + sizeof(ushort), length - sizeof(ushort));
        position += length;
        return segment;
    }

    /// <summary>Reads the picture header fields.</summary>
    /// <param name="body">The picture header payload.</param>
    /// <returns>The picture parameters.</returns>
    /// <exception cref="InvalidDataException">The picture header length is invalid.</exception>
    private static JpegXsPicture ReadPicture(ReadOnlySpan<byte> body)
    {
        if (body.Length != PictureBytes)
        {
            throw new InvalidDataException("Invalid JPEG XS picture header length.");
        }

        var bits = new MostSignificantBitReader(body);
        var codestreamBytes = bits.Read(LengthBits);
        bits.Skip(LengthBits); // Profile and level do not select the coding tools.
        var width = (int)bits.Read(WordBits);
        var height = (int)bits.Read(WordBits);
        var precinctWidth = (int)bits.Read(WordBits);
        var sliceHeight = (int)bits.Read(WordBits);
        var components = (int)bits.Read(ByteBits);
        var coding = ReadCoding(ref bits);
        var picture = new JpegXsPicture(new ImageSize(width, height), codestreamBytes, precinctWidth, sliceHeight, components, coding);
        ValidatePicture(picture);
        return picture;
    }

    /// <summary>Reads the transform and entropy coding fields.</summary>
    /// <param name="bits">The remaining picture header fields.</param>
    /// <returns>The coding parameters.</returns>
    /// <exception cref="InvalidDataException">The coefficient precision is invalid.</exception>
    private static JpegXsCoding ReadCoding(ref MostSignificantBitReader bits)
    {
        ValidateGroups(ref bits);
        var precision = (int)bits.Read(ByteBits);
        var fractional = (int)bits.Read(NibbleBits);
        if (bits.Read(NibbleBits) != CoefficientGroupSize)
        {
            throw new InvalidDataException("Invalid JPEG XS coefficient precision.");
        }

        var sliceMode = (int)bits.Read(NibbleBits);
        var transform = (int)bits.Read(NibbleBits);
        var horizontal = (int)bits.Read(NibbleBits);
        var vertical = (int)bits.Read(NibbleBits);
        var flags = (byte)bits.Read(ByteBits);
        return new(precision, fractional, sliceMode, transform, horizontal, vertical, flags);
    }

    /// <summary>Checks the required coding group sizes.</summary>
    /// <param name="bits">The picture header reader.</param>
    /// <exception cref="InvalidDataException">A coding group size is invalid.</exception>
    private static void ValidateGroups(ref MostSignificantBitReader bits)
    {
        var coefficients = bits.Read(ByteBits);
        var significance = bits.Read(ByteBits);
        if (coefficients != CoefficientGroupSize || significance != SignificanceGroupSize)
        {
            throw new InvalidDataException("Invalid JPEG XS coding group size.");
        }
    }

    /// <summary>Rejects picture parameters outside the marker syntax.</summary>
    /// <param name="picture">The picture parameters.</param>
    /// <exception cref="InvalidDataException">The picture dimensions or component count are invalid.</exception>
    private static void ValidatePicture(in JpegXsPicture picture)
    {
        if (picture.Size.Width == 0 || picture.Size.Height == 0 || picture.SliceHeight == 0
            || picture.Components is < 1 or > MaximumComponents)
        {
            throw new InvalidDataException("Invalid JPEG XS picture dimensions or component count.");
        }

        ValidateTransform(picture.Coding);
    }

    /// <summary>Checks the decomposition depths and component transform identifier.</summary>
    /// <param name="coding">The coding parameters.</param>
    /// <exception cref="InvalidDataException">A transform parameter is invalid.</exception>
    private static void ValidateTransform(JpegXsCoding coding)
    {
        if (coding.Horizontal > MaximumHorizontal || coding.Vertical > MaximumVertical || coding.Vertical > coding.Horizontal
            || coding.Transform is not (0 or 1 or BayerTransform))
        {
            throw new InvalidDataException("Invalid JPEG XS transform parameters.");
        }
    }

    /// <summary>Finds the component and weights tables and the first slice.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="components">The declared component count.</param>
    /// <param name="position">The byte offset of the next marker.</param>
    /// <param name="cancellationToken">Cancels table parsing.</param>
    /// <returns>The table locations.</returns>
    /// <exception cref="InvalidDataException">A required picture table is missing.</exception>
    private static JpegXsTables ReadTables(ReadOnlySpan<byte> source, int components, ref int position, CancellationToken cancellationToken)
    {
        var tables = new JpegXsTables(0, 0, 0, false);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = ReadMarker(source, position);
            if (marker == Slice)
            {
                return tables.ComponentsOffset != 0 && tables.WeightsOffset != 0
                    ? tables
                    : throw new InvalidDataException("JPEG XS is missing a required picture table.");
            }

            position += sizeof(ushort);
            var offset = position + sizeof(ushort);
            var body = ReadSegment(source, ref position);
            tables = ReadTable(marker, body, offset, components, tables);
        }
    }

    /// <summary>Validates and records a picture table.</summary>
    /// <param name="marker">The table marker code.</param>
    /// <param name="body">The table payload.</param>
    /// <param name="offset">The payload byte offset.</param>
    /// <param name="components">The declared component count.</param>
    /// <param name="tables">The tables encountered so far.</param>
    /// <returns>The updated table locations.</returns>
    /// <exception cref="InvalidDataException">The table marker is unexpected or has an invalid body length.</exception>
    private static JpegXsTables ReadTable(ushort marker, ReadOnlySpan<byte> body, int offset, int components, JpegXsTables tables)
    {
        switch (marker)
        {
            case Components when tables.ComponentsOffset == 0:
            {
                ValidateComponents(body, components);
                return tables with { ComponentsOffset = offset };
            }

            case Weights when tables.WeightsOffset == 0 && !body.IsEmpty && body.Length % PairSize == 0:
            {
                return tables with { WeightsOffset = offset, WeightsLength = body.Length };
            }

            case Comment:
            {
                return tables;
            }

            case >= Nonlinearity and <= Registration:
            {
                return tables with { HasOptionalCoding = true };
            }

            default:
            {
                throw new InvalidDataException("Unexpected JPEG XS picture table.");
            }
        }
    }

    /// <summary>Checks the component precision and sampling entries.</summary>
    /// <param name="body">The component table payload.</param>
    /// <param name="components">The declared component count.</param>
    /// <exception cref="InvalidDataException">A component entry or the table length is invalid.</exception>
    private static void ValidateComponents(ReadOnlySpan<byte> body, int components)
    {
        const int MinimumPrecision = 8;
        const int MaximumPrecision = 16;
        const int LowNibble = (1 << NibbleBits) - 1;
        if (body.Length != components * PairSize)
        {
            throw new InvalidDataException("Invalid JPEG XS component table length.");
        }

        for (var index = 0; index < body.Length; index += PairSize)
        {
            var sampling = body[index + 1];
            if (body[index] is < MinimumPrecision or > MaximumPrecision
                || sampling >> NibbleBits == 0 || (sampling & LowNibble) == 0)
            {
                throw new InvalidDataException("Invalid JPEG XS component precision or sampling.");
            }
        }
    }

    /// <summary>Reads a marker or segment word at the supplied byte offset.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="position">The byte offset.</param>
    /// <returns>The marker or segment word.</returns>
    /// <exception cref="InvalidDataException">The marker word is truncated.</exception>
    private static ushort ReadMarker(ReadOnlySpan<byte> source, int position)
    {
        if (source.Length - position < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JPEG XS marker.");
        }

        return BinaryPrimitives.ReadUInt16BigEndian(source[position..]);
    }
}
