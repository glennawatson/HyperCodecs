// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Finds a native codestream in a JP2 or single-codestream JPX file.</summary>
internal static class Jp2Boxes
{
    /// <summary>The length of a basic, non-extended box header.</summary>
    internal const int HeaderSize = sizeof(uint) * 2;

    /// <summary>The type of a default JP2 header.</summary>
    private const uint DefaultHeader = 0x6A703268;

    /// <summary>The type of a contiguous codestream.</summary>
    private const uint Contiguous = 0x6A703263;

    /// <summary>Reads the codestream or returns the raw input.</summary>
    /// <param name="source">The input bytes.</param>
    /// <param name="cancellationToken">Cancels box discovery.</param>
    /// <returns>The raw codestream.</returns>
    /// <exception cref="InvalidDataException">The box sequence is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> GetCodestream(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        GetCodestream(source, Jpeg2000PdfReadMode.Strict, cancellationToken);

    /// <summary>Finds the codestream with the requested physical-end policy.</summary>
    /// <param name="source">The input bytes.</param>
    /// <param name="mode">Whether to recover an incomplete final codestream box.</param>
    /// <param name="cancellationToken">Cancels box discovery.</param>
    /// <returns>The raw codestream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> GetCodestream(ReadOnlySpan<byte> source, Jpeg2000PdfReadMode mode, CancellationToken cancellationToken) =>
        GetBorrowedCodestream(ReadFileBoxes(source, preferJp2: true, retainJpxHeaders: false, mode, cancellationToken));

    /// <summary>Separates JP2 channel metadata from its optional mapping boxes.</summary>
    /// <param name="file">The selected JP2, JPH or raw image.</param>
    /// <param name="cancellationToken">Cancels box discovery.</param>
    /// <param name="palette">The optional palette and component mapping payloads.</param>
    /// <param name="profile">The optional restricted ICC transform.</param>
    /// <returns>The logical channel associations, or the default value for a raw codestream.</returns>
    /// <exception cref="InvalidDataException">The box sequence is invalid.</exception>
    internal static Jp2Channels ReadRasterChannels(
        scoped in Jpeg2000FileBoxes file,
        CancellationToken cancellationToken,
        out Jp2PaletteBoxes palette,
        out IccMatrixTransform profile)
    {
        if (file.HeaderBoxes.Default.Present)
        {
            return ReadColorHeader(file.HeaderBoxes.Default.Payload, file.IsJph, cancellationToken, out palette, out profile);
        }

        palette = default;
        profile = default;
        return default;
    }

    /// <summary>Finds the headers without rendering the JPEG 2000 image.</summary>
    /// <param name="source">A raw codestream or a JP2 or JPX wrapper.</param>
    /// <param name="token">Cancels box discovery.</param>
    /// <returns>The codestream and applicable header boxes.</returns>
    /// <exception cref="InvalidDataException">The wrapper declares neither JP2 nor JPX compatibility.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000FileBoxes ReadFileBoxes(ReadOnlySpan<byte> source, CancellationToken token) =>
        ReadFileBoxes(source, preferJp2: false, retainJpxHeaders: true, Jpeg2000PdfReadMode.Strict, token);

    /// <summary>Finds the codestream and headers for the image registry's JP2 fallback policy.</summary>
    /// <param name="source">The wrapped file or raw codestream.</param>
    /// <param name="retainHeaders">Whether to retain the JPX presentation boxes.</param>
    /// <param name="token">Cancels box discovery.</param>
    /// <returns>The file's selected codestream and headers.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000FileBoxes ReadImageBoxes(ReadOnlySpan<byte> source, bool retainHeaders, CancellationToken token) =>
        ReadFileBoxes(source, preferJp2: true, retainHeaders, Jpeg2000PdfReadMode.Strict, token);

    /// <summary>Gets the codestream when it can be borrowed from the input without assembly.</summary>
    /// <param name="file">The located codestream and file metadata.</param>
    /// <returns>The codestream in the original file.</returns>
    /// <exception cref="NotSupportedException">Scattered fragments require caller-owned scratch space.</exception>
    internal static ReadOnlySpan<byte> GetBorrowedCodestream(Jpeg2000FileBoxes file) => file.Fragments.ByteCount == 0
        ? file.Codestream
        : throw new NotSupportedException("Use GetFileMetadata with a codestream buffer for scattered JPX fragments.");

    /// <summary>Consumes one bounded box, including extended and final-box lengths.</summary>
    /// <param name="source">The unconsumed sequence of boxes.</param>
    /// <param name="type">The type read from the header.</param>
    /// <returns>The box payload.</returns>
    /// <exception cref="InvalidDataException">The box extends outside its containing span.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> ReadBox(scoped ref ReadOnlySpan<byte> source, out uint type) =>
        ReadBox(ref source, Jpeg2000PdfReadMode.Strict, out type);

    /// <summary>Requires at most one complete box of a given type per header.</summary>
    /// <param name="previous">A payload of the same type already encountered in the header.</param>
    /// <param name="current">The new box payload.</param>
    /// <param name="minimumLength">The smallest complete box payload.</param>
    /// <returns>The bounded payload bytes.</returns>
    /// <exception cref="InvalidDataException">There is a duplicate box or its count is truncated.</exception>
    internal static ReadOnlySpan<byte> ReadUniqueBox(scoped ReadOnlySpan<byte> previous, ReadOnlySpan<byte> current, int minimumLength) =>
        previous.IsEmpty && current.Length >= minimumLength ? current : throw new InvalidDataException("Duplicate or truncated JP2 channel metadata box.");

    /// <summary>Consumes a box, permitting a short payload only for a final contiguous codestream.</summary>
    /// <param name="source">The unconsumed sequence of boxes.</param>
    /// <param name="mode">Whether to recover a truncated codestream payload.</param>
    /// <param name="type">The type read from the header.</param>
    /// <returns>The physically available box payload.</returns>
    /// <exception cref="InvalidDataException">A header or other box payload is truncated.</exception>
    private static ReadOnlySpan<byte> ReadBox(scoped ref ReadOnlySpan<byte> source, Jpeg2000PdfReadMode mode, out uint type)
    {
        if (source.Length < HeaderSize)
        {
            throw new InvalidDataException("Truncated JP2 box header.");
        }

        var headerSize = HeaderSize;
        ulong length = BinaryPrimitives.ReadUInt32BigEndian(source);
        type = BinaryPrimitives.ReadUInt32BigEndian(source[sizeof(uint)..]);
        if (length == 1)
        {
            headerSize += sizeof(ulong);
            if (source.Length < headerSize)
            {
                throw new InvalidDataException("Truncated extended JP2 box length.");
            }

            length = BinaryPrimitives.ReadUInt64BigEndian(source[HeaderSize..]);
        }
        else if (length == 0)
        {
            length = (ulong)source.Length;
        }

        if (type == Contiguous && mode == Jpeg2000PdfReadMode.Compatible)
        {
            length = Math.Min(length, (ulong)source.Length);
        }

        if (length < (ulong)headerSize || length > (ulong)source.Length)
        {
            throw new InvalidDataException("Invalid JP2 box length.");
        }

        var box = source[headerSize..(int)length];
        source = source[(int)length..];
        return box;
    }

    /// <summary>Consumes the JPEG 2000 signature and file type box.</summary>
    /// <param name="source">Advances past FTYP.</param>
    /// <returns>The file type payload.</returns>
    /// <exception cref="InvalidDataException">The signature or file type box is missing.</exception>
    private static ReadOnlySpan<byte> ReadFileType(scoped ref ReadOnlySpan<byte> source)
    {
        var signature = Jpeg2000Image.Jp2Signature;
        if (!source.StartsWith(signature))
        {
            throw new InvalidDataException("Invalid JPEG 2000 signature.");
        }

        source = source[signature.Length..];
        var fileType = ReadBox(ref source, out var type);
        const uint FileType = 0x66747970;
        return type == FileType ? fileType : throw new InvalidDataException("The JPEG 2000 file has no File Type box.");
    }

    /// <summary>Finds JP2H and the following JP2C (T.800 I.5.1).</summary>
    /// <param name="boxes">The top-level boxes after FTYP.</param>
    /// <param name="mode">Whether to recover an incomplete final codestream box.</param>
    /// <param name="token">Cancels box discovery.</param>
    /// <returns>The JP2 header and codestream.</returns>
    /// <exception cref="InvalidDataException">There is no codestream after the JP2 header.</exception>
    private static Jpeg2000FileBoxes ReadJp2Boxes(ReadOnlySpan<byte> boxes, Jpeg2000PdfReadMode mode, CancellationToken token)
    {
        var headers = default(Jpeg2000FileBoxesHeaders);
        while (!boxes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var payload = ReadBox(ref boxes, mode, out var type);
            if (type == DefaultHeader)
            {
                headers.Default = new(payload);
            }

            if (type == Contiguous && headers.Default.Present)
            {
                return new(payload, headers, false);
            }
        }

        throw new InvalidDataException("The JP2 file has no contiguous codestream.");
    }

    /// <summary>Checks the compatibility list for a four-byte brand.</summary>
    /// <param name="fileType">The file type box payload.</param>
    /// <param name="brand">The four-byte brand.</param>
    /// <returns>Whether the brand is listed.</returns>
    private static bool HasBrand(ReadOnlySpan<byte> fileType, ReadOnlySpan<byte> brand)
    {
        const int CompatOffset = 2 * sizeof(uint);
        if (fileType.Length < CompatOffset || fileType.Length % sizeof(uint) != 0)
        {
            return false;
        }

        for (var index = CompatOffset; index < fileType.Length; index += sizeof(uint))
        {
            if (fileType.Slice(index, sizeof(uint)).SequenceEqual(brand))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks the major brand, minor version and compatibility brand in T.814 D.3.</summary>
    /// <param name="fileType">The payload of the file type box.</param>
    /// <returns>Whether the file declares a JPH wrapper.</returns>
    /// <exception cref="InvalidDataException">A JPH major brand lacks version zero or the required compatibility entry.</exception>
    private static bool IsJph(ReadOnlySpan<byte> fileType)
    {
        if (!fileType.StartsWith("jph "u8))
        {
            return false;
        }

        if (!HasBrand(fileType, "jph "u8) || BinaryPrimitives.ReadUInt32BigEndian(fileType[sizeof(uint)..]) != 0)
        {
            throw new InvalidDataException("The JPH file type declaration is invalid.");
        }

        return true;
    }

    /// <summary>Finds the codestream and the applicable presentation headers.</summary>
    /// <param name="source">A raw codestream or JPEG 2000 file wrapper.</param>
    /// <param name="preferJp2">Whether to use the JP2 fallback of a JP2-compatible JPX file.</param>
    /// <param name="retainJpxHeaders">Whether to resolve JPX presentation boxes in addition to the codestream.</param>
    /// <param name="mode">Whether to recover an incomplete final codestream box.</param>
    /// <param name="token">Cancels box discovery.</param>
    /// <returns>The codestream and requested headers.</returns>
    /// <exception cref="InvalidDataException">The file type is not a valid JPEG 2000 wrapper.</exception>
    private static Jpeg2000FileBoxes ReadFileBoxes(ReadOnlySpan<byte> source, bool preferJp2, bool retainJpxHeaders, Jpeg2000PdfReadMode mode, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (source.StartsWith(Jpeg2000Image.CodestreamSignature))
        {
            return new(source, default, false);
        }

        var boxes = source;
        var fileType = ReadFileType(ref boxes);
        if (IsJph(fileType))
        {
            var file = ReadJp2Boxes(boxes, mode, token);
            Jpeg2000HighThroughputCoding.ValidateWrappedCodestream(file.Codestream);
            return file with { IsJph = true };
        }

        var jp2 = HasBrand(fileType, "jp2 "u8);
        if (jp2 && (preferJp2 || !fileType.StartsWith("jpx "u8)))
        {
            return ReadJp2Boxes(boxes, mode, token);
        }

        if (HasBrand(fileType, "jpx "u8))
        {
            return ReadJpxBoxes(source, boxes, retainJpxHeaders, HasBrand(fileType, "jpxb"u8), mode, token);
        }

        return jp2 ? ReadJp2Boxes(boxes, mode, token) : throw new InvalidDataException("The file does not declare JP2 or JPX compatibility.");
    }

    /// <summary>Resolves the single codestream or the declared JPX Baseline fallback (T.801 M.9.2.2).</summary>
    /// <param name="source">The full JPX file containing the fragments.</param>
    /// <param name="boxes">The top-level boxes following FTYP.</param>
    /// <param name="retainHeaders">Whether to return the JPX metadata superboxes.</param>
    /// <param name="baseline">Whether the file declares a complete first-layer fallback.</param>
    /// <param name="mode">Whether to recover an incomplete final codestream box.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The codestream or its fragment list and the requested headers.</returns>
    /// <exception cref="InvalidDataException">A required JPX box is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">Composition is required and no baseline fallback is declared.</exception>
    private static Jpeg2000FileBoxes ReadJpxBoxes(ReadOnlySpan<byte> source, ReadOnlySpan<byte> boxes, bool retainHeaders, bool baseline, Jpeg2000PdfReadMode mode, CancellationToken token)
    {
        const uint ReaderRequirements = 0x72726571;
        const uint Fragments = 0x6674626C; // ftbl
        const uint Composition = 0x636F6D70;
        var requirements = ReadBox(ref boxes, out var first);
        if (first != ReaderRequirements)
        {
            throw new InvalidDataException("A JPX Reader Requirements box must follow the File Type box.");
        }

        ValidateJpxRequirements(requirements);
        var headers = default(Jpeg2000FileBoxesHeaders);
        ReadOnlySpan<byte> codestream = default;
        var fragments = default(Jpeg2000FragmentList);
        var hasCodestream = false;
        while (!boxes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var payload = ReadBox(ref boxes, mode, out var type);
            switch (type)
            {
                case ReaderRequirements:
                    {
                        throw new InvalidDataException("A JPX file contains more than one Reader Requirements box.");
                    }

                case Composition when !baseline:
                    {
                        throw new NotSupportedException("JPX composition is not supported by native decoding.");
                    }

                case Contiguous or Fragments when !hasCodestream:
                    {
                        hasCodestream = true;
                        codestream = type == Fragments ? Jpeg2000Fragments.Read(source, payload, token, out fragments) : ReadContiguous(payload);
                        break;
                    }

                case Contiguous or Fragments when !baseline:
                    {
                        throw new NotSupportedException("JPX files with multiple codestreams require a baseline fallback.");
                    }

                default:
                    {
                        if (retainHeaders)
                        {
                            RetainJpxHeader(type, payload, baseline, ref headers);
                        }

                        break;
                    }
            }
        }

        return hasCodestream ? new(codestream, headers, true) { Fragments = fragments, Source = source } : throw new InvalidDataException("The JPX file has no codestream.");
    }

    /// <summary>Checks that the codestream box has a payload.</summary>
    /// <param name="payload">The contiguous codestream box contents.</param>
    /// <returns>The encoded codestream bytes.</returns>
    /// <exception cref="InvalidDataException">The box is empty.</exception>
    private static ReadOnlySpan<byte> ReadContiguous(ReadOnlySpan<byte> payload) =>
        payload.IsEmpty ? throw new InvalidDataException("The JPX codestream is empty.") : payload;

    /// <summary>Collects defaults and the first codestream and layer headers in their own file order (T.801 M.11.5–7).</summary>
    /// <param name="type">The top-level box type.</param>
    /// <param name="payload">The bounded payload.</param>
    /// <param name="baseline">Whether later codestreams and layers can be ignored.</param>
    /// <param name="headers">The files' header boxes.</param>
    /// <exception cref="NotSupportedException">The file contains multiple compositing layers.</exception>
    private static void RetainJpxHeader(uint type, ReadOnlySpan<byte> payload, bool baseline, ref Jpeg2000FileBoxesHeaders headers)
    {
        const uint CodestreamHeader = 0x6A706368;
        const uint LayerHeader = 0x6A706C68;
        switch (type)
        {
            case DefaultHeader:
                {
                    headers.Default = TakeHeader(headers.Default.Present, payload);
                    break;
                }

            case CodestreamHeader when !baseline || !headers.Codestream.Present:
                {
                    headers.Codestream = TakeHeader(headers.Codestream.Present, payload);
                    break;
                }

            case LayerHeader when !baseline || !headers.Layer.Present:
                {
                    if (headers.Layer.Present)
                    {
                        throw new NotSupportedException("JPEG 2000 metadata requires a single JPX compositing layer.");
                    }

                    headers.Layer = new(payload);
                    break;
                }
        }
    }

    /// <summary>Rejects repeated header boxes for a single codestream.</summary>
    /// <param name="present">Whether this header was encountered.</param>
    /// <param name="payload">The new header's bounded payload.</param>
    /// <returns>The discovered header.</returns>
    /// <exception cref="InvalidDataException">A box of this header type was encountered earlier in the file.</exception>
    private static Jpeg2000FileBoxesBox TakeHeader(bool present, ReadOnlySpan<byte> payload) => present
        ? throw new InvalidDataException("Duplicate header in a single-codestream JPEG 2000 file.")
        : new(payload);

    /// <summary>Validates the size of the standard and vendor feature tables (T.801 Table M.15).</summary>
    /// <param name="data">The Reader Requirements payload.</param>
    /// <exception cref="InvalidDataException">A mask or feature table has an invalid length.</exception>
    private static void ValidateJpxRequirements(ReadOnlySpan<byte> data)
    {
        const int MinimumLength = 1 + sizeof(ushort) + sizeof(uint);
        const int MaskBytesTwo = 2;
        const int MaskBytesFour = 4;
        const int MaskBytesEight = 8;
        const int VendorUuidBytes = 16;
        if (data.Length < MinimumLength || data[0] is not (1 or MaskBytesTwo or MaskBytesFour or MaskBytesEight))
        {
            throw new InvalidDataException("Invalid JPX Reader Requirements mask length.");
        }

        var mask = data[0];
        var standardOffset = 1 + mask + mask;
        if (data.Length < standardOffset + sizeof(uint))
        {
            throw new InvalidDataException("Truncated JPX Reader Requirements masks.");
        }

        var count = BinaryPrimitives.ReadUInt16BigEndian(data[standardOffset..]);
        var vendorOffset = standardOffset + sizeof(ushort) + (count * (sizeof(ushort) + mask));
        if (vendorOffset > data.Length - sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JPX Reader Requirements standard features.");
        }

        var vendorCount = BinaryPrimitives.ReadUInt16BigEndian(data[vendorOffset..]);
        if (data.Length != vendorOffset + sizeof(ushort) + (vendorCount * (VendorUuidBytes + mask)))
        {
            throw new InvalidDataException("Invalid JPX Reader Requirements vendor features.");
        }
    }

    /// <summary>Reads enumerated grayscale or RGB and its optional channel definitions (T.800 I.5.3).</summary>
    /// <param name="boxes">The child boxes inside JP2H.</param>
    /// <param name="jph">Whether the T.814 Annex D rules apply.</param>
    /// <param name="cancellationToken">Cancels box discovery.</param>
    /// <param name="palette">The optional palette and component mapping.</param>
    /// <param name="profile">The optional restricted ICC transform.</param>
    /// <returns>The associations of logical image channels with colour and opacity.</returns>
    /// <exception cref="InvalidDataException">The header lacks the mandatory image and color boxes.</exception>
    /// <exception cref="NotSupportedException">The channel layout is unsupported.</exception>
    private static Jp2Channels ReadColorHeader(ReadOnlySpan<byte> boxes, bool jph, CancellationToken cancellationToken, out Jp2PaletteBoxes palette, out IccMatrixTransform profile)
    {
        profile = default;
        const int ImageHeaderSize = 14;
        const int UnknownColorOffset = 12;
        var information = ReadBox(ref boxes, out var type);
        if (type != 0x69686472 || information.Length != ImageHeaderSize)
        {
            throw new InvalidDataException("The JP2 image header is missing or invalid.");
        }

        var components = BinaryPrimitives.ReadUInt16BigEndian(information[(sizeof(uint) + sizeof(uint))..]);
        var unspecified = jph && information[UnknownColorOffset] != 0;
        var colors = 0;
        var declared = false;
        var colorSpace = default(Jpeg2000ColorSpace);
        ReadOnlySpan<byte> definition = [];
        ReadOnlySpan<byte> entries = [];
        ReadOnlySpan<byte> mapping = [];
        while (!boxes.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var box = ReadBox(ref boxes, out type);
            switch (type)
            {
                case 0x636F6C72 when colors == 0:
                    {
                        declared = true;
                        colors = Jp2ColorSpecification.Read(box, jph, cancellationToken, out profile, out colorSpace);
                        break;
                    }

                case 0x63646566:
                    {
                        definition = ReadUniqueBox(definition, box, sizeof(ushort));
                        break;
                    }

                case 0x70636C72:
                    {
                        entries = ReadUniqueBox(entries, box, Jp2PaletteBoxes.HeaderBytes);
                        break;
                    }

                case 0x636D6170:
                    {
                        mapping = ReadUniqueBox(mapping, box, Jp2PaletteBoxes.MappingBytes);
                        break;
                    }
            }
        }

        palette = Jp2PaletteBoxes.Create(entries, mapping);
        var channelCount = mapping.IsEmpty ? components : mapping.Length / Jp2PaletteBoxes.MappingBytes;
        colors = JphColors(colors, new(jph && declared, unspecified && !declared), channelCount);
        return ResolveChannels(colors, components, channelCount, definition, jph, cancellationToken) with { ColorSpace = colorSpace };
    }

    /// <summary>Resolves a JPH file whose colour boxes are all outside the renderer or absent.</summary>
    /// <param name="colors">The colours declared by a supported COLR box, or zero.</param>
    /// <param name="state">Whether a JPH COLR box was present, and whether T.814 D.2 leaves the colourspace unspecified.</param>
    /// <param name="channelCount">The logical channel count.</param>
    /// <returns>The declared colours, or one grey channel or three RGB channels for an unspecified colourspace.</returns>
    /// <exception cref="NotSupportedException">A valid JPH colour declaration uses a space the renderer cannot convert.</exception>
    private static int JphColors(int colors, JphColorState state, int channelCount)
    {
        if (colors != 0)
        {
            return colors;
        }

        if (state.Declared)
        {
            throw new NotSupportedException("The JPH file declares no colour space that can be rendered.");
        }

        if (!state.Unspecified)
        {
            return 0;
        }

        return channelCount < Jpeg2000Header.ColorComponents ? 1 : Jpeg2000Header.ColorComponents;
    }

    /// <summary>Uses the implicit order only when the codestream contains exactly the required colours.</summary>
    /// <param name="colors">The number of colours declared by COLR.</param>
    /// <param name="components">The number of codestream components declared by IHDR.</param>
    /// <param name="channelCount">The number of logical channels after component mapping.</param>
    /// <param name="definition">The optional channel definitions.</param>
    /// <param name="jph">Whether the JPH channel types and repeated colours of T.814 D.6 apply.</param>
    /// <param name="token">Cancels channel validation.</param>
    /// <returns>The resolved channel map.</returns>
    /// <exception cref="InvalidDataException">A mandatory declaration is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">The component count exceeds the direct decoder's capacity.</exception>
    private static Jp2Channels ResolveChannels(int colors, int components, int channelCount, ReadOnlySpan<byte> definition, bool jph, CancellationToken token)
    {
        if (colors == 0 || components == 0 || (definition.IsEmpty && colors != channelCount))
        {
            throw new InvalidDataException("The JP2 colour and channel declarations are incomplete.");
        }

        if (components > Jpeg2000Header.MaximumComponents || channelCount > byte.MaxValue)
        {
            throw new NotSupportedException("The JP2 component or channel count is not supported.");
        }

        var channels = definition.IsEmpty ? Jp2Channels.Opaque(colors) : Jp2ChannelDefinition.Read(definition, colors, channelCount, jph, token);
        return channels with { Components = components };
    }

    /// <summary>The JPH colour declarations that matter when no supported COLR box was found.</summary>
    /// <param name="Declared">Whether the JPH header has a COLR box.</param>
    /// <param name="Unspecified">Whether the JPH header has no COLR box and a nonzero UnkC.</param>
    private readonly record struct JphColorState(bool Declared, bool Unspecified);
}
