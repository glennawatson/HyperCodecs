// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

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

    /// <summary>Assembles both the codestream and the presentation payloads in separate caller buffers.</summary>
    /// <param name="source">The complete JPEG 2000 file.</param>
    /// <param name="codestreamBuffer">Assembly storage for the codestream.</param>
    /// <param name="presentationBuffer">Assembly storage for noncontiguous header data.</param>
    /// <param name="token">Cancels discovery, assembly and validation.</param>
    /// <returns>Metadata borrowing the original data and any scratch bytes it uses.</returns>
    /// <exception cref="ArgumentException">The used bytes of the presentation buffer overlap the input or codestream workspace.</exception>
    internal static Jpeg2000FileMetadata Read(ReadOnlySpan<byte> source, Span<byte> codestreamBuffer, Span<byte> presentationBuffer, CancellationToken token)
    {
        var file = Jp2Boxes.ReadFileBoxes(source, token);
        var presentationBytes = GetPresentationScratchByteCount(in file, token);
        ArgumentOutOfRangeException.ThrowIfLessThan(presentationBuffer.Length, presentationBytes, nameof(presentationBuffer));
        ArgumentOutOfRangeException.ThrowIfLessThan(codestreamBuffer.Length, file.Fragments.ByteCount, nameof(codestreamBuffer));
        presentationBuffer = presentationBuffer[..presentationBytes];
        if (presentationBuffer.Overlaps(source) || presentationBuffer.Overlaps(codestreamBuffer[..file.Fragments.ByteCount]))
        {
            throw new ArgumentException("JPX presentation storage must not overlap the encoded file or the assembled codestream.", nameof(presentationBuffer));
        }

        if (file.Fragments.ByteCount != 0)
        {
            file = file with { Codestream = Jpeg2000Fragments.Copy(source, file.Fragments, codestreamBuffer, token) };
        }

        return ReadPresentation(in file, presentationBuffer, token);
    }

    /// <summary>Measures the storage needed to assemble scattered presentation payloads.</summary>
    /// <param name="file">The parsed wrapper and original offset origin.</param>
    /// <param name="token">Cancels range validation.</param>
    /// <returns>The scratch bytes needed, or zero for borrowed metadata.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetPresentationScratchByteCount(scoped in Jpeg2000FileBoxes file, CancellationToken token) =>
        Jpeg2000CrossReferences.AddLength(
            Jpeg2000CrossReferences.GetScratchByteCount(file.Source, file.HeaderBoxes.Codestream.Payload, token),
            Jpeg2000CrossReferences.GetScratchByteCount(file.Source, file.HeaderBoxes.Layer.Payload, token));

    /// <summary>Resolves the image layout and validates the presentation metadata.</summary>
    /// <param name="file">The assembled codestream and its optional presentation boxes.</param>
    /// <param name="token">Cancels reading the presentation box data.</param>
    /// <returns>The validated image metadata.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000FileMetadata ReadPresentation(scoped in Jpeg2000FileBoxes file, CancellationToken token) => ReadPresentation(in file, [], token);

    /// <summary>Resolves image metadata, preserving the payloads assembled in caller storage.</summary>
    /// <param name="file">The assembled codestream and its presentation boxes.</param>
    /// <param name="scratch">Unused presentation assembly storage.</param>
    /// <param name="token">Cancels parsing and assembly.</param>
    /// <returns>The validated image metadata.</returns>
    internal static Jpeg2000FileMetadata ReadPresentation(scoped in Jpeg2000FileBoxes file, Span<byte> scratch, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(file.Codestream);
        var defaults = file.HeaderBoxes.Default;
        var reconstructed = layout.HasDecorrelation ? Jpeg2000DecorrelationImage.ReadDepths(file.Codestream, layout, token).Count : layout.Components;
        var output = layout with { Components = reconstructed };
        if (!defaults.Present && !file.IsJpx)
        {
            return new(in file, output, default, default, 0);
        }

        if (defaults.Present && !file.IsJpx)
        {
            ValidateJp2ImageHeader(defaults.Payload, layout);
        }

        var shared = ReadHeader(defaults.Payload, Scope.Default, [], [], token, out _);
        var component = ReadHeader(file.HeaderBoxes.Codestream.Payload, Scope.Codestream, file.Source, scratch, token, out var used);
        var layer = ReadHeader(file.HeaderBoxes.Layer.Payload, Scope.Layer, file.Source, scratch[used..], token, out _);
        var palette = Jp2PaletteBoxes.Create(Inherit(component.Palette, shared.Palette), Inherit(component.Mapping, shared.Mapping));
        palette.ValidateChannels(reconstructed, token);
        var channels = palette.MappingCount == 0 ? reconstructed : palette.MappingCount;
        var presentation = ResolvePresentation(defaults.Payload, shared.Definitions, layer, channels);
        var definitionCount = ValidateDefinitions(presentation.Definitions, channels, token);
        var metadata = new Jpeg2000FileMetadata(in file, output, presentation, palette, definitionCount);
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
        var information = Jp2Boxes.ReadBox(ref header, out var type);
        if (type != ImageHeader || information.Length != ImageHeaderBytes)
        {
            throw new InvalidDataException("The JP2 image header is missing or invalid.");
        }

        var height = BinaryPrimitives.ReadUInt32BigEndian(information);
        var width = BinaryPrimitives.ReadUInt32BigEndian(information[sizeof(uint)..]);
        var components = BinaryPrimitives.ReadUInt16BigEndian(information[ComponentOffset..]);
        if (height != (uint)layout.Size.Height || width != (uint)layout.Size.Width || components != layout.Components)
        {
            throw new InvalidDataException("The JP2 image header differs from the codestream layout.");
        }
    }

    /// <summary>Reads the allowed metadata fields from each header scope (T.801 M.11.5–7).</summary>
    /// <param name="boxes">The immediate child boxes.</param>
    /// <param name="scope">Defines which boxes can override the defaults.</param>
    /// <param name="source">The full file, for local cross-reference offsets.</param>
    /// <param name="scratch">Unused presentation assembly storage.</param>
    /// <param name="token">Cancels box discovery.</param>
    /// <param name="used">The number of scratch bytes for this header.</param>
    /// <returns>The header's presentation declarations.</returns>
    private static Header ReadHeader(ReadOnlySpan<byte> boxes, Scope scope, ReadOnlySpan<byte> source, Span<byte> scratch, CancellationToken token, out int used)
    {
        var result = default(Header);
        used = 0;
        while (!boxes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var payload = Jp2Boxes.ReadBox(ref boxes, out var type);
            if (type == Jpeg2000CrossReferences.BoxType && scope != Scope.Default)
            {
                payload = Jpeg2000CrossReferences.Resolve(source, payload, scratch[used..], token, out type, out var bytes);
                used += bytes;
            }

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

            case Jpeg2000LayerRegistrationBox.BoxType:
                {
                    result.Registration = Jp2Boxes.ReadUniqueBox(result.Registration, payload, sizeof(uint));
                    break;
                }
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
        Jpeg2000LayerRegistration? registration = layer.Registration.IsEmpty ? null : Jpeg2000LayerRegistrationBox.Read(layer.Registration);
        if (layer.Opacity.IsEmpty)
        {
            return new(colors, Inherit(layer.Definitions, sharedDefinitions), [], Jpeg2000AlphaAssociation.None, registration);
        }

        if (!layer.Definitions.IsEmpty)
        {
            throw new InvalidDataException("A JPX layer cannot contain both OPCT and CDEF.");
        }

        return layer.Opacity[0] switch
        {
            0 when layer.Opacity.Length == 1 && channels > 1 => new(colors, [], [], Jpeg2000AlphaAssociation.Straight, registration),
            1 when layer.Opacity.Length == 1 && channels > 1 => new(colors, [], [], Jpeg2000AlphaAssociation.Premultiplied, registration),
            Jpeg2000ChromaKey.OpacityType when layer.Opacity.Length > Jpeg2000ChromaKey.PrefixBytes && layer.Opacity[1] == channels =>
                new(colors, [], layer.Opacity[Jpeg2000ChromaKey.PrefixBytes..], Jpeg2000AlphaAssociation.None, registration),
            _ => throw new InvalidDataException("Invalid JPX opacity box."),
        };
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
