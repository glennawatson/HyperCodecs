// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Resolves the channel and colour boxes of a single JP2 or JPX image.</summary>
internal static class Jpeg2000MetadataReader
{
    /// <summary>Selects a JP2 default header or a JPX per-codestream or per-layer override.</summary>
    private enum Scope
    {
        /// <summary>Read both kinds of metadata in JP2H.</summary>
        Default = 0,

        /// <summary>Read the palette and mapping overrides in JPCH.</summary>
        Codestream = 1,

        /// <summary>Read colour and opacity overrides in JPLH.</summary>
        Layer = 2,
    }

    /// <summary>Reads raw or wrapped image metadata without reconstructing samples.</summary>
    /// <param name="source">The encoded JPEG 2000 image.</param>
    /// <param name="token">Cancels header, channel and opacity parsing.</param>
    /// <returns>The metadata borrowed from the source.</returns>
    internal static Jpeg2000FileMetadata Read(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var file = Jp2Boxes.ReadFileBoxes(source, token);
        _ = Jp2Boxes.GetBorrowedCodestream(file);
        return ReadPresentation(in file, token);
    }

    /// <summary>Assembles local fragments only when the codestream cannot be borrowed directly.</summary>
    /// <param name="source">The encoded JPEG 2000 image.</param>
    /// <param name="codestreamBuffer">The separate scratch space for scattered fragments.</param>
    /// <param name="token">Cancels parsing and assembly.</param>
    /// <returns>The metadata borrowed from the input and the codestream from either input or scratch space.</returns>
    internal static Jpeg2000FileMetadata Read(ReadOnlySpan<byte> source, Span<byte> codestreamBuffer, CancellationToken token)
    {
        var file = Jp2Boxes.ReadFileBoxes(source, token);
        if (file.Fragments.ByteCount != 0)
        {
            file = file with { Codestream = Jpeg2000Fragments.Copy(source, file.Fragments, codestreamBuffer, token) };
        }

        return ReadPresentation(in file, token);
    }

    /// <summary>Resolves the image layout and validates the presentation metadata.</summary>
    /// <param name="file">The assembled codestream and its optional presentation boxes.</param>
    /// <param name="token">Cancels reading the presentation box data.</param>
    /// <returns>The validated image metadata.</returns>
    internal static Jpeg2000FileMetadata ReadPresentation(scoped in Jpeg2000FileBoxes file, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(file.Codestream);
        var defaults = file.HeaderBoxes.Default;
        if (!defaults.Present && !file.IsJpx)
        {
            return new(in file, layout, default, default, 0);
        }

        if (defaults.Present && !file.IsJpx)
        {
            ValidateJp2ImageHeader(defaults.Payload, layout);
        }

        var shared = ReadHeader(defaults.Payload, Scope.Default, token);
        var component = file.HeaderBoxes.Codestream.Present ? ReadHeader(file.HeaderBoxes.Codestream.Payload, Scope.Codestream, token) : default;
        var layer = file.HeaderBoxes.Layer.Present ? ReadHeader(file.HeaderBoxes.Layer.Payload, Scope.Layer, token) : default;
        var palette = Jp2PaletteBoxes.Create(Inherit(component.Palette, shared.Palette), Inherit(component.Mapping, shared.Mapping));
        palette.ValidateChannels(layout.Components, token);
        var channels = palette.MappingCount == 0 ? layout.Components : palette.MappingCount;
        var presentation = ResolvePresentation(defaults.Payload, shared.Definitions, layer, channels);
        var definitionCount = ValidateDefinitions(presentation.Definitions, channels, token);
        var metadata = new Jpeg2000FileMetadata(in file, layout, presentation, palette, definitionCount);
        if (!presentation.ChromaKey.IsEmpty)
        {
            Jpeg2000ChromaKey.Read(presentation.ChromaKey, in metadata, [], token);
        }

        return metadata;
    }

    /// <summary>Checks that the obligatory JP2 IHDR describes the decoded reference grid and component count.</summary>
    /// <param name="header">The JP2H superbox.</param>
    /// <param name="layout">The codestream SIZ layout.</param>
    /// <exception cref="InvalidDataException">The JP2 image header is invalid or inconsistent with SIZ.</exception>
    private static void ValidateJp2ImageHeader(ReadOnlySpan<byte> header, in Jpeg2000HeaderLayout layout)
    {
        const uint ImageHeader = 0x69686472;
        const int ImageHeaderBytes = 14;
        const int ComponentOffset = sizeof(uint) + sizeof(uint);
        var info = Jp2Boxes.ReadBox(ref header, out var type);
        if (type != ImageHeader || info.Length != ImageHeaderBytes)
        {
            throw new InvalidDataException("The JP2 image header is missing or invalid.");
        }

        var height = BinaryPrimitives.ReadUInt32BigEndian(info);
        var width = BinaryPrimitives.ReadUInt32BigEndian(info[sizeof(uint)..]);
        var components = BinaryPrimitives.ReadUInt16BigEndian(info[ComponentOffset..]);
        if (height != (uint)layout.Size.Height || width != (uint)layout.Size.Width || components != layout.Components)
        {
            throw new InvalidDataException("The JP2 image header differs from the codestream layout.");
        }
    }

    /// <summary>Reads the allowed metadata fields from each header scope (T.801 M.11.5–7).</summary>
    /// <param name="boxes">The immediate child boxes.</param>
    /// <param name="scope">Defines which boxes can override the defaults.</param>
    /// <param name="token">Cancels box discovery.</param>
    /// <returns>The header's presentation declarations.</returns>
    private static Header ReadHeader(ReadOnlySpan<byte> boxes, Scope scope, CancellationToken token)
    {
        var result = default(Header);
        while (!boxes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var payload = Jp2Boxes.ReadBox(ref boxes, out var type);
            if (scope == Scope.Layer)
            {
                ReadLayerBox(type, payload, ref result);
            }
            else
            {
                ReadSourceBox(type, payload, scope, ref result);
            }
        }

        return result;
    }

    /// <summary>Collects boxes that describe the source components before layer mapping.</summary>
    /// <param name="type">The bounded box's identification code.</param>
    /// <param name="payload">The child box data.</param>
    /// <param name="scope">The default header or the specific codestream.</param>
    /// <param name="result">The collected headers.</param>
    private static void ReadSourceBox(uint type, ReadOnlySpan<byte> payload, Scope scope, ref Header result)
    {
        const uint Palette = 0x70636C72;
        const uint Mapping = 0x636D6170;
        const uint Definitions = 0x63646566;
        const uint Reference = 0x63726566;
        switch (type)
        {
            case Palette:
                {
                    result.Palette = Jp2Boxes.ReadUniqueBox(result.Palette, payload, Jp2PaletteBoxes.HeaderBytes);
                    break;
                }

            case Mapping:
                {
                    result.Mapping = Jp2Boxes.ReadUniqueBox(result.Mapping, payload, Jp2PaletteBoxes.MappingBytes);
                    break;
                }

            case Definitions when scope == Scope.Default:
                {
                    result.Definitions = Jp2Boxes.ReadUniqueBox(result.Definitions, payload, sizeof(ushort));
                    break;
                }

            case Reference when scope == Scope.Codestream:
                {
                    CheckReference(payload);
                    break;
                }
        }
    }

    /// <summary>Collects boxes specific to JPX compositing-layer presentation.</summary>
    /// <param name="type">The bounded box's identification code.</param>
    /// <param name="payload">The child box data.</param>
    /// <param name="result">The collected metadata.</param>
    private static void ReadLayerBox(uint type, ReadOnlySpan<byte> payload, ref Header result)
    {
        const uint ColorGroup = 0x63677270;
        const uint Definitions = 0x63646566;
        const uint Opacity = 0x6F706374;
        const uint Registration = 0x63726567;
        const uint Reference = 0x63726566;
        switch (type)
        {
            case ColorGroup:
                {
                    result.ColorGroup = Jp2Boxes.ReadUniqueBox(result.ColorGroup, payload, Jp2Boxes.HeaderSize);
                    break;
                }

            case Definitions:
                {
                    result.Definitions = Jp2Boxes.ReadUniqueBox(result.Definitions, payload, sizeof(ushort));
                    break;
                }

            case Opacity:
                {
                    result.Opacity = Jp2Boxes.ReadUniqueBox(result.Opacity, payload, 1);
                    break;
                }

            case Registration:
                {
                    result.Registration = Jp2Boxes.ReadUniqueBox(result.Registration, payload, sizeof(uint));
                    break;
                }

            case Reference:
                {
                    CheckReference(payload);
                    break;
                }
        }
    }

    /// <summary>Rejects unhandled cross-references that change the sample interpretation (T.801 M.11.4).</summary>
    /// <param name="payload">The cross-reference box payload.</param>
    /// <exception cref="InvalidDataException">The target type is missing.</exception>
    /// <exception cref="NotSupportedException">The referenced box changes the presentation of the image.</exception>
    private static void CheckReference(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < sizeof(uint))
        {
            throw new InvalidDataException("A JPX cross-reference has no target type.");
        }

        var type = BinaryPrimitives.ReadUInt32BigEndian(payload);
        if (type is 0x63677270 or 0x636F6C72 or 0x63646566 or 0x6F706374 or 0x63726567 or 0x70636C72 or 0x636D6170)
        {
            throw new NotSupportedException("Cross-referenced JPX colour, channel and registration boxes are not supported.");
        }
    }

    /// <summary>Uses the per-layer presentation declarations when present, otherwise applying JP2 defaults.</summary>
    /// <param name="sharedColors">The default header containing COLR declarations.</param>
    /// <param name="sharedDefinitions">The default CDEF payload.</param>
    /// <param name="layer">The JPX layer overrides.</param>
    /// <param name="channels">The number of logical channels.</param>
    /// <returns>The source views and registration of the selected layer.</returns>
    /// <exception cref="InvalidDataException">The layer has an invalid or conflicting opacity declaration.</exception>
    private static Jpeg2000MetadataReaderPresentation ResolvePresentation(
        ReadOnlySpan<byte> sharedColors,
        ReadOnlySpan<byte> sharedDefinitions,
        Header layer,
        int channels)
    {
        var colors = Inherit(layer.ColorGroup, sharedColors);
        var registration = ReadRegistration(layer.Registration);
        if (layer.Opacity.IsEmpty)
        {
            return new(colors, Inherit(layer.Definitions, sharedDefinitions), [], Jpeg2000AlphaAssociation.None, registration);
        }

        if (!layer.Definitions.IsEmpty)
        {
            throw new InvalidDataException("A JPX layer cannot contain both OPCT and CDEF.");
        }

        const byte ChromaKey = 2;
        return layer.Opacity[0] switch
        {
            0 when layer.Opacity.Length == 1 && channels > 1 => new(colors, [], [], Jpeg2000AlphaAssociation.Straight, registration),
            1 when layer.Opacity.Length == 1 && channels > 1 => new(colors, [], [], Jpeg2000AlphaAssociation.Premultiplied, registration),
            ChromaKey when layer.Opacity.Length > ChromaKey && layer.Opacity[1] == channels =>
                new(colors, [], layer.Opacity[ChromaKey..], Jpeg2000AlphaAssociation.None, registration),
            _ => throw new InvalidDataException("Invalid JPX opacity box."),
        };
    }

    /// <summary>Reads one codestream's scale and offset on the layer grid (T.801 M.11.7.7, Corrigendum 3).</summary>
    /// <param name="source">The optional CREG payload.</param>
    /// <returns>The explicit registration, if present.</returns>
    /// <exception cref="InvalidDataException">The registration does not describe a valid placement of the single codestream.</exception>
    private static Jpeg2000LayerRegistration? ReadRegistration(ReadOnlySpan<byte> source)
    {
        const int StepOffset = sizeof(uint) + sizeof(ushort);
        const int RegistrationLength = StepOffset + sizeof(uint);
        const int HorizontalOffset = StepOffset + sizeof(ushort);
        const int VerticalOffset = HorizontalOffset + 1;
        if (source.IsEmpty)
        {
            return null;
        }

        if (source.Length != RegistrationLength || BinaryPrimitives.ReadUInt16BigEndian(source[sizeof(uint)..]) != 0)
        {
            throw new InvalidDataException("JPX registration must describe the single available codestream.");
        }

        var value = new Jpeg2000LayerRegistration(
            BinaryPrimitives.ReadUInt16BigEndian(source),
            BinaryPrimitives.ReadUInt16BigEndian(source[sizeof(ushort)..]),
            source[StepOffset],
            source[StepOffset + 1],
            source[HorizontalOffset],
            source[VerticalOffset]);
        return value.IsValid
            ? value
            : throw new InvalidDataException("A JPX registration has an invalid resolution or offset.");
    }

    /// <summary>Checks that every CDEF record refers to a mapped logical channel.</summary>
    /// <param name="source">The optional CDEF payload.</param>
    /// <param name="channelCount">The number of logical channels.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>The count of validated association records.</returns>
    /// <exception cref="InvalidDataException">An association refers to a nonexistent channel.</exception>
    private static int ValidateDefinitions(ReadOnlySpan<byte> source, int channelCount, CancellationToken token)
    {
        var count = source.IsEmpty ? 0 : Jp2ChannelDefinition.ReadCount(source);
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            if (Jp2ChannelDefinition.GetEntry(source, index).Channel >= channelCount)
            {
                throw new InvalidDataException("A JPEG 2000 channel definition refers to a nonexistent logical channel.");
            }
        }

        return count;
    }

    /// <summary>Applies one box override without copying its data (T.801 M.5.5).</summary>
    /// <param name="preferred">The box associated with the codestream or layer.</param>
    /// <param name="shared">The default box from JP2H.</param>
    /// <returns>The effective payload.</returns>
    private static ReadOnlySpan<byte> Inherit(ReadOnlySpan<byte> preferred, ReadOnlySpan<byte> shared) => preferred.IsEmpty ? shared : preferred;

    /// <summary>Stores optional boxes found in one header scope.</summary>
    private ref struct Header
    {
        /// <summary>Gets or sets the palette cells and precision descriptors.</summary>
        internal ReadOnlySpan<byte> Palette { get; set; }

        /// <summary>Gets or sets the logical channel mapping.</summary>
        internal ReadOnlySpan<byte> Mapping { get; set; }

        /// <summary>Gets or sets the explicit channel definitions.</summary>
        internal ReadOnlySpan<byte> Definitions { get; set; }

        /// <summary>Gets or sets the layer's alternative colour declarations.</summary>
        internal ReadOnlySpan<byte> ColorGroup { get; set; }

        /// <summary>Gets or sets the OPCT payload.</summary>
        internal ReadOnlySpan<byte> Opacity { get; set; }

        /// <summary>Gets or sets the explicit codestream registration.</summary>
        internal ReadOnlySpan<byte> Registration { get; set; }
    }
}
