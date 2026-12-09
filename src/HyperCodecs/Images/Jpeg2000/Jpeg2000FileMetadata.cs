// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Exposes the native presentation metadata of one JPEG 2000 image without decoding pixels or copying source bytes.</summary>
[DebuggerDisplay("{Size}, {Components} components, {Channels} channels")]
public readonly ref struct Jpeg2000FileMetadata
{
    /// <summary>The effective metadata slices in the source image.</summary>
    private readonly Jpeg2000MetadataReaderPresentation _presentation;

    /// <summary>The validated palette and component mapping data.</summary>
    private readonly Jp2PaletteBoxes _palette;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000FileMetadata"/> struct.</summary>
    /// <param name="file">The bounded image source and its wrapping mode.</param>
    /// <param name="layout">The geometry and component count from SIZ.</param>
    /// <param name="presentation">The effective presentation metadata.</param>
    /// <param name="palette">The validated native mapping and palette.</param>
    /// <param name="definitionCount">The validated number of CDEF records.</param>
    internal Jpeg2000FileMetadata(
        scoped in Jpeg2000FileBoxes file,
        scoped in Jpeg2000HeaderLayout layout,
        Jpeg2000MetadataReaderPresentation presentation,
        Jp2PaletteBoxes palette,
        int definitionCount)
    {
        Codestream = file.Codestream;
        IsJpx = file.IsJpx;
        IsJph = file.IsJph;
        Size = layout.Size;
        Components = layout.Components;
        ChannelDefinitions = definitionCount;
        _presentation = presentation;
        _palette = palette;
    }

    /// <summary>Gets the raw codestream, which can be passed directly to the native sample decoder.</summary>
    public ReadOnlySpan<byte> Codestream { get; }

    /// <summary>Gets the dimensions of the codestream's reference grid before any layer registration.</summary>
    public ImageSize Size { get; }

    /// <summary>Gets the number of reconstructed native components, before palette and channel mapping.</summary>
    public int Components { get; }

    /// <summary>Gets whether the wrapper uses JPX layer metadata.</summary>
    public bool IsJpx { get; }

    /// <summary>Gets whether the source is wrapped in a High-Throughput JPEG 2000 file.</summary>
    public bool IsJph { get; }

    /// <summary>Gets the number of logical channels after component mapping.</summary>
    public int Channels => _palette.MappingCount == 0 ? Components : _palette.MappingCount;

    /// <summary>Gets the number of explicit CDEF associations, not necessarily the number of channels.</summary>
    public int ChannelDefinitions { get; }

    /// <summary>Gets the number of rows in the palette, or zero if no palette is present.</summary>
    public int PaletteEntries => _palette.EntryCount;

    /// <summary>Gets the number of columns in the palette.</summary>
    public int PaletteColumns => _palette.ColumnCount;

    /// <summary>Gets the number of long samples needed to expand the complete native palette.</summary>
    public int PaletteSampleCount => PaletteEntries * PaletteColumns;

    /// <summary>Gets the association of the last logical channel when JPX OPCT defines opacity without CDEF.</summary>
    public Jpeg2000AlphaAssociation ImplicitOpacity => _presentation.Opacity;

    /// <summary>Gets the number of native values in the JPX chroma key, or zero if it is absent.</summary>
    public int ChromaKeyValues => _presentation.ChromaKey.IsEmpty ? 0 : Channels;

    /// <summary>Gets the layer registration when the file supplies it explicitly.</summary>
    public Jpeg2000LayerRegistration? Registration => _presentation.Registration;

    /// <summary>Gets the palette and logical channel mapping resolved for this layer.</summary>
    internal Jp2PaletteBoxes Palette => _palette;

    /// <summary>Gets the CDEF payload resolved for this layer.</summary>
    internal ReadOnlySpan<byte> ChannelDefinitionPayload => _presentation.Definitions;

    /// <summary>Copies the CRG offsets in codestream component order, or zeroes the component entries when CRG is absent.</summary>
    /// <param name="destination">At least one slot per native component, separate from the input bytes. Extra slots are unchanged.</param>
    /// <param name="cancellationToken">Cancels scanning the main header and copying the offsets.</param>
    /// <returns>Whether a CRG marker was present, including a marker with only zero offsets.</returns>
    /// <exception cref="ArgumentException">The output overlaps the codestream.</exception>
    public bool CopyComponentRegistrations(scoped Span<Jpeg2000ComponentRegistration> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, Components, nameof(destination));
        destination = destination[..Components];
        if (Codestream.Overlaps(MemoryMarshal.AsBytes(destination)))
        {
            throw new ArgumentException("Registration output must not overlap the codestream.", nameof(destination));
        }

        var layout = Jpeg2000Header.ReadSize(Codestream);
        var payload = Jpeg2000Header.ReadRegistration(Codestream, layout, cancellationToken);
        if (payload.IsEmpty)
        {
            destination.Clear();
            return false;
        }

        if (layout.HasDecorrelation)
        {
            CopyDecorrelationRegistrations(payload, layout.Components, destination, cancellationToken);
        }
        else
        {
            Jpeg2000ComponentRegistrationMarker.Read(payload, destination, cancellationToken);
        }

        return true;
    }

    /// <summary>Gets the colour declarations from the effective header or JPX colour group.</summary>
    /// <param name="cancellationToken">Cancels box enumeration.</param>
    /// <returns>The supported declaration methods in file order.</returns>
    public Jpeg2000ColorSpecifications GetColorSpecifications(CancellationToken cancellationToken) =>
        new(_presentation.ColorBoxes, IsJpx, IsJph, cancellationToken);

    /// <summary>Finds the source component and optional palette column for one logical channel.</summary>
    /// <param name="channel">The zero-based logical channel.</param>
    /// <returns>The direct or palette-indexed sample source.</returns>
    public Jpeg2000ChannelMapping GetChannelMapping(int channel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, Channels);
        return _palette.MappingCount == 0 ? new(channel, -1) : _palette.GetChannel(channel, Components);
    }

    /// <summary>Gets the precision after nonlinear reconstruction and any palette lookup.</summary>
    /// <param name="channel">The zero-based logical channel.</param>
    /// <returns>The precision of the direct component or its palette column.</returns>
    public Jpeg2000SamplePrecision GetChannelPrecision(int channel)
    {
        var mapping = GetChannelMapping(channel);
        if (!mapping.IsDirect)
        {
            return GetPalettePrecision(mapping.Column);
        }

        var layout = Jpeg2000Header.ReadSize(Codestream);
        var depths = layout.HasDecorrelation ? Jpeg2000DecorrelationImage.ReadDepths(Codestream, layout, CancellationToken.None) : default;
        if (!layout.HasNonlinearity)
        {
            return layout.HasDecorrelation ? depths.GetPrecision(mapping.Component) : Jpeg2000Header.GetComponentPrecision(Codestream, mapping.Component);
        }

        Span<Jpeg2000SamplePrecision> initial = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumNativeComponents];
        using var buffer = new Jpeg2000LayerBuffer<Jpeg2000SamplePrecision>(initial);
        var precisions = buffer.Scratch(Components);
        Jpeg2000NonlinearPlanes.ReadPrecisions(Codestream, layout, precisions, depths, Jpeg2000SamplePrecision.MaximumDeclaredBits, CancellationToken.None);
        return precisions[mapping.Component];
    }

    /// <summary>Gets one explicit association from CDEF, preserving its wire order.</summary>
    /// <param name="index">The zero-based association record, not a channel number.</param>
    /// <returns>The explicitly declared channel, kind and association.</returns>
    public Jpeg2000ChannelDefinition GetChannelDefinition(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, ChannelDefinitions);
        return Jp2ChannelDefinition.GetEntry(_presentation.Definitions, index);
    }

    /// <summary>Gets the original precision and signedness of a palette column.</summary>
    /// <param name="column">The zero-based palette column.</param>
    /// <returns>The native palette precision.</returns>
    public Jpeg2000SamplePrecision GetPalettePrecision(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, PaletteColumns);
        return new(_palette.Precision(column), _palette.IsSigned(column));
    }

    /// <summary>Copies the native values of one palette column in entry order.</summary>
    /// <param name="column">The zero-based palette column.</param>
    /// <param name="destination">At least <see cref="PaletteEntries"/> elements. Extra elements are unchanged.</param>
    /// <param name="cancellationToken">Cancels palette decoding.</param>
    public void CopyPaletteColumn(int column, scoped Span<long> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, PaletteColumns);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, PaletteEntries, nameof(destination));
        _palette.CopyColumn(column, destination[..PaletteEntries], cancellationToken);
    }

    /// <summary>Copies the JPX chroma key in logical channel order, preserving each channel's signed range.</summary>
    /// <param name="destination">At least <see cref="ChromaKeyValues"/> elements. Extra elements are unchanged.</param>
    /// <param name="cancellationToken">Cancels reading the key.</param>
    public void CopyChromaKey(scoped Span<long> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, ChromaKeyValues, nameof(destination));
        Jpeg2000ChromaKey.Read(_presentation.ChromaKey, in this, destination[..ChromaKeyValues], cancellationToken);
    }

    /// <summary>Copies a registration shared by all inputs to the reconstructed lattice.</summary>
    /// <param name="payload">The registration marker in coded component order.</param>
    /// <param name="codedCount">The number of coded components.</param>
    /// <param name="destination">The reconstructed component offsets.</param>
    /// <param name="token">Cancels parsing the registration.</param>
    /// <exception cref="NotSupportedException">The coded components have different registration offsets.</exception>
    private static void CopyDecorrelationRegistrations(ReadOnlySpan<byte> payload, int codedCount, Span<Jpeg2000ComponentRegistration> destination, CancellationToken token)
    {
        Span<Jpeg2000ComponentRegistration> initial = stackalloc Jpeg2000ComponentRegistration[Jpeg2000Header.MaximumNativeComponents];
        using var buffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentRegistration>(initial);
        var coded = buffer.Scratch(codedCount);
        Jpeg2000ComponentRegistrationMarker.Read(payload, coded, token);
        var shared = coded[0];
        if (coded.ContainsAnyExcept(shared))
        {
            throw new NotSupportedException("JPEG 2000 array decorrelation needs a common component registration offset.");
        }

        destination.Fill(shared);
    }
}
