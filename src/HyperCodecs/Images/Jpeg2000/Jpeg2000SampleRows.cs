// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads byte rows directly from decoded JPEG 2000 planes without creating a second raster.</summary>
[DebuggerDisplay("{Size}")]
public readonly ref struct Jpeg2000SampleRows
{
    /// <summary>The logical channel routes in the source file.</summary>
    private readonly Jpeg2000FileMetadata _metadata;

    /// <summary>The decoded reference grid and its origin.</summary>
    private readonly Jpeg2000PlanarInformation _layout;

    /// <summary>The decoded component grids.</summary>
    private readonly ReadOnlySpan<Jpeg2000ComponentPlane> _planes;

    /// <summary>The reconstructed native samples.</summary>
    private readonly Jpeg2000RowSampleStorage _samples;

    /// <summary>The expanded palette in column order.</summary>
    private readonly ReadOnlySpan<long> _palette;

    /// <summary>The caller-owned component offsets, in native component order.</summary>
    private readonly ReadOnlySpan<Jpeg2000ComponentRegistration> _registrations;

    /// <summary>The optional registered output grid.</summary>
    private readonly Jpeg2000PresentationGrid _grid;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000SampleRows"/> struct.</summary>
    /// <param name="metadata">The logical channel routes in the source file.</param>
    /// <param name="layout">The decoded reference grid.</param>
    /// <param name="planes">The decoded component grids.</param>
    /// <param name="samples">The reconstructed native samples.</param>
    /// <param name="palette">The expanded palette, in column order.</param>
    /// <param name="registrations">The optional offsets, in component order.</param>
    /// <param name="grid">The registered presentation grid, or default for native rows.</param>
    private Jpeg2000SampleRows(
        Jpeg2000FileMetadata metadata,
        Jpeg2000PlanarInformation layout,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        Jpeg2000RowSampleStorage samples,
        ReadOnlySpan<long> palette,
        ReadOnlySpan<Jpeg2000ComponentRegistration> registrations,
        scoped in Jpeg2000PresentationGrid grid)
    {
        _metadata = metadata;
        _layout = layout;
        _planes = planes;
        _samples = samples;
        _palette = palette;
        _registrations = registrations;
        _grid = grid;
    }

    /// <summary>Gets the dimensions in the decoded or requested registered grid.</summary>
    public ImageSize Size => _grid.Active ? _grid.Size : _layout.Size;

    /// <summary>Creates a row reader that borrows the encoded metadata, decoded samples and expanded palette.</summary>
    /// <param name="metadata">The metadata for the decoded codestream.</param>
    /// <param name="layout">The reference grid returned by the native planar decoder.</param>
    /// <param name="planes">The component descriptions returned by the planar layout reader for the same reduction.</param>
    /// <param name="samples">The reconstructed samples from <see cref="Jpeg2000Decoder.DecodePlanar(ReadOnlySpan{byte}, Span{int}, CancellationToken)"/>.</param>
    /// <param name="paletteWorkspace">At least <see cref="Jpeg2000FileMetadata.PaletteSampleCount"/> elements, separate from the source and unchanged while the reader is in use.</param>
    /// <param name="cancellationToken">Cancels validation and palette expansion.</param>
    /// <returns>A reader whose rows use the reference grid, without applying colour conversion or layer registration.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000SampleRows Create(
        Jpeg2000FileMetadata metadata,
        Jpeg2000PlanarInformation layout,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        ReadOnlySpan<int> samples,
        Span<long> paletteWorkspace,
        CancellationToken cancellationToken) => CreateCore(metadata, layout, planes, new(samples), paletteWorkspace, cancellationToken);

    /// <summary>Creates a row reader over native Part 1 component samples through 38 bits without narrowing the planes.</summary>
    /// <param name="metadata">The metadata for the decoded codestream.</param>
    /// <param name="layout">The grid returned by the wide planar decoder.</param>
    /// <param name="planes">The wide component descriptions for that same resolution.</param>
    /// <param name="samples">The reconstructed samples from <see cref="Jpeg2000Decoder.DecodeWidePlanar(ReadOnlySpan{byte}, Span{long}, CancellationToken)"/>.</param>
    /// <param name="paletteWorkspace">At least <see cref="Jpeg2000FileMetadata.PaletteSampleCount"/> elements, separate from the source and unchanged while the reader is in use.</param>
    /// <param name="cancellationToken">Cancels validation and palette expansion.</param>
    /// <returns>A reader using the decoded reference grid.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000SampleRows CreateWide(
        Jpeg2000FileMetadata metadata,
        Jpeg2000PlanarInformation layout,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        ReadOnlySpan<long> samples,
        Span<long> paletteWorkspace,
        CancellationToken cancellationToken) => CreateCore(metadata, layout, planes, new(samples), paletteWorkspace, cancellationToken);

    /// <summary>Applies CRG component placement and single-codestream JPX CREG registration to subsequent rows.</summary>
    /// <param name="reduction">The same dyadic reduction used to decode the native planes.</param>
    /// <param name="workspace">At least one slot per component, separate from the inputs and unchanged while the resulting reader is in use.</param>
    /// <param name="cancellationToken">Cancels validation and component registration discovery.</param>
    /// <returns>A reader that selects the nearest registered sample, taking the lower sample on ties and extending the edges.</returns>
    /// <exception cref="ArgumentException">The planes do not belong to the selected codestream reduction.</exception>
    public Jpeg2000SampleRows WithRegistration(int reduction, Span<Jpeg2000ComponentRegistration> workspace, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfLessThan(workspace.Length, _layout.Components, nameof(workspace));
        ValidateRegistrationLayout(reduction, cancellationToken);
        workspace = workspace[.._layout.Components];
        ValidateDestination(MemoryMarshal.AsBytes(workspace), nameof(workspace));

        var layout = Jpeg2000Header.ReadSize(_metadata.Codestream);
        var hasComponents = _metadata.CopyComponentRegistrations(workspace, cancellationToken);
        var registration = _metadata.Registration;
        if (!hasComponents && registration is not { IsIdentity: false })
        {
            return this;
        }

        var grid = Jpeg2000PresentationGrid.Create(_layout, layout.Grid.Image, registration, reduction);
        return new(_metadata, _layout, _planes, _samples, _palette, workspace, grid);
    }

    /// <summary>Writes the selected logical channels as interleaved bytes in the caller's order.</summary>
    /// <param name="y">The zero-based row in the decoded image.</param>
    /// <param name="channels">The logical channel indices from the file metadata, in output order.</param>
    /// <param name="destination">At least width × channel count bytes, separate from the inputs. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels copying the row.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyRow(int y, scoped ReadOnlySpan<int> channels, scoped Span<byte> destination, CancellationToken cancellationToken) =>
        CopyRowCore(y, channels, destination, -1, false, [], cancellationToken);

    /// <summary>Writes interleaved straight colour bytes and a separate opacity row.</summary>
    /// <param name="y">The zero-based row in the decoded image.</param>
    /// <param name="channels">The logical colour channels in output order.</param>
    /// <param name="destination">At least width × channel count bytes, separate from the inputs and mask. Extra bytes are unchanged.</param>
    /// <param name="opacityChannel">The logical channel containing opacity.</param>
    /// <param name="premultiplied">Whether to divide colour by its associated opacity before reducing to eight bits.</param>
    /// <param name="opacity">At least width bytes, separate from the inputs and colour row. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels copying the row.</param>
    public void CopyRow(int y, scoped ReadOnlySpan<int> channels, scoped Span<byte> destination, int opacityChannel, bool premultiplied, scoped Span<byte> opacity, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(opacityChannel);
        ArgumentOutOfRangeException.ThrowIfLessThan(opacity.Length, Size.Width, nameof(opacity));
        CopyRowCore(y, channels, destination, opacityChannel, premultiplied, opacity[..Size.Width], cancellationToken);
    }

    /// <summary>Writes zero for pixels matching the native JPX chroma key and 255 for other pixels.</summary>
    /// <param name="y">The zero-based row in the decoded image.</param>
    /// <param name="destination">At least width bytes, separate from the inputs. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels comparing the native samples.</param>
    public void CopyChromaKeyMask(int y, scoped Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateRow(y);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, Size.Width, nameof(destination));
        destination = destination[..Size.Width];
        ValidateDestination(destination, nameof(destination));

        // T.801 M.11.7.6 stores the key count in one byte. Compare native values before quantizing.
        Span<long> key = stackalloc long[byte.MaxValue];
        _metadata.CopyChromaKey(key, cancellationToken);
        Jpeg2000RowWriter.WriteKey(this, y, key[.._metadata.ChromaKeyValues], destination, 1, cancellationToken);
    }

    /// <summary>Writes raw component indices for a consumer with its own colour table, without applying the file's palette or scaling.</summary>
    /// <param name="y">The zero-based row in the decoded image.</param>
    /// <param name="component">The index of a native codestream component, not a mapped channel.</param>
    /// <param name="destination">At least width bytes, separate from the inputs. Indices are clipped to 0–255; extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels copying the row.</param>
    public void CopyIndexRow(int y, int component, scoped Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateRow(y);
        ArgumentOutOfRangeException.ThrowIfNegative(component);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(component, _layout.Components);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, Size.Width, nameof(destination));
        destination = destination[..Size.Width];
        ValidateDestination(destination, nameof(destination));

        // The consumer's table uses the original integer index, not its position in the precision range.
        var channel = CreateChannel(component, [], new(Jpeg2000SamplePrecision.ByteBits, false), y);
        Jpeg2000RowWriter.WriteSingle(channel, destination, 1, cancellationToken);
    }

    /// <summary>Converts an sYCC or e-sYCC row to packed sRGB8 without quantizing the input channels first.</summary>
    /// <param name="y">The zero-based row in the decoded image.</param>
    /// <param name="layout">The caller's selected colour declaration and logical channel order.</param>
    /// <param name="destination">At least three bytes per pixel for red, green and blue. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels copying the row.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyLumaChromaRowAsRedGreenBlue(int y, Jpeg2000LumaChromaLayout layout, scoped Span<byte> destination, CancellationToken cancellationToken) =>
        CopyLumaChromaRowCore(y, layout, destination, -1, false, [], cancellationToken);

    /// <summary>Converts an sYCC or e-sYCC row to straight sRGB8 and writes a separate opacity row.</summary>
    /// <param name="y">The zero-based row in the decoded image.</param>
    /// <param name="layout">The caller's selected colour declaration and logical channel order.</param>
    /// <param name="destination">At least three bytes per pixel for red, green and blue. Extra bytes are unchanged.</param>
    /// <param name="opacityChannel">The logical channel containing opacity.</param>
    /// <param name="premultiplied">Whether to divide out associated opacity in the original sample range.</param>
    /// <param name="opacity">At least width bytes, separate from the colour destination. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels copying the row.</param>
    public void CopyLumaChromaRowAsRedGreenBlue(
        int y,
        Jpeg2000LumaChromaLayout layout,
        scoped Span<byte> destination,
        int opacityChannel,
        bool premultiplied,
        scoped Span<byte> opacity,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(opacityChannel);
        ArgumentOutOfRangeException.ThrowIfLessThan(opacity.Length, Size.Width, nameof(opacity));
        CopyLumaChromaRowCore(y, layout, destination, opacityChannel, premultiplied, opacity[..Size.Width], cancellationToken);
    }

    /// <summary>Converts a JPX CIELab row to packed sRGB8 using the native sample precision.</summary>
    /// <param name="y">The zero-based row in the decoded image.</param>
    /// <param name="layout">The selected colour declaration and logical CIELab channel order.</param>
    /// <param name="destination">At least three bytes per pixel for red, green and blue. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels copying the row.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyLabRowAsRedGreenBlue(int y, in Jpeg2000CieLabLayout layout, scoped Span<byte> destination, CancellationToken cancellationToken) =>
        CopyLabRowCore(y, layout, destination, -1, false, [], cancellationToken);

    /// <summary>Converts a JPX CIELab row to straight sRGB8 and writes a separate opacity row.</summary>
    /// <param name="y">The zero-based row in the decoded image.</param>
    /// <param name="layout">The selected colour declaration and logical CIELab channel order.</param>
    /// <param name="destination">At least three bytes per pixel for red, green and blue. Extra bytes are unchanged.</param>
    /// <param name="opacityChannel">The logical channel containing opacity.</param>
    /// <param name="premultiplied">Whether to divide out associated opacity before decoding Lab coordinates.</param>
    /// <param name="opacity">At least width bytes, separate from the colour destination. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels copying the row.</param>
    public void CopyLabRowAsRedGreenBlue(
        int y,
        in Jpeg2000CieLabLayout layout,
        scoped Span<byte> destination,
        int opacityChannel,
        bool premultiplied,
        scoped Span<byte> opacity,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(opacityChannel);
        ArgumentOutOfRangeException.ThrowIfLessThan(opacity.Length, Size.Width, nameof(opacity));
        CopyLabRowCore(y, layout, destination, opacityChannel, premultiplied, opacity[..Size.Width], cancellationToken);
    }

    /// <summary>Resolves a logical channel to one row of native samples and its palette, if any.</summary>
    /// <param name="channel">The logical channel index.</param>
    /// <param name="y">The zero-based reference row.</param>
    /// <returns>The data needed to read this channel at any reference column.</returns>
    internal Jpeg2000RowChannel GetChannel(int channel, int y)
    {
        var mapping = _metadata.GetChannelMapping(channel);
        ref readonly var plane = ref _planes[mapping.Component];
        var column = mapping.IsDirect ? default : _palette.Slice(mapping.Column * _metadata.PaletteEntries, _metadata.PaletteEntries);
        var precision = mapping.IsDirect ? plane.Precision : _metadata.GetPalettePrecision(mapping.Column);
        return CreateChannel(mapping.Component, column, precision, y);
    }

    /// <summary>Checks the sample layout and borrows it with any expanded palette.</summary>
    /// <param name="metadata">The wrapper metadata.</param>
    /// <param name="layout">The decoded grid.</param>
    /// <param name="planes">The native component descriptors.</param>
    /// <param name="samples">The original 32- or 64-bit component planes.</param>
    /// <param name="paletteWorkspace">Receives the expanded palette columns.</param>
    /// <param name="token">Cancels validation and palette expansion.</param>
    /// <returns>The reader on the native grid.</returns>
    private static Jpeg2000SampleRows CreateCore(
        Jpeg2000FileMetadata metadata,
        Jpeg2000PlanarInformation layout,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        Jpeg2000RowSampleStorage samples,
        Span<long> paletteWorkspace,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(layout.Size.Width, nameof(layout));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(layout.Size.Height, nameof(layout));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(layout.Components, nameof(layout));
        ArgumentOutOfRangeException.ThrowIfNotEqual(layout.Components, metadata.Components, nameof(layout));
        ArgumentOutOfRangeException.ThrowIfNegative(layout.SampleCount, nameof(layout));
        ArgumentOutOfRangeException.ThrowIfLessThan(planes.Length, layout.Components, nameof(planes));
        ArgumentOutOfRangeException.ThrowIfLessThan(samples.Length, layout.SampleCount, nameof(samples));
        ArgumentOutOfRangeException.ThrowIfLessThan(paletteWorkspace.Length, metadata.PaletteSampleCount, nameof(paletteWorkspace));

        planes = planes[..layout.Components];
        var maximum = samples.IsWide ? Jpeg2000SamplePrecision.MaximumDeclaredBits : Jpeg2000SamplePrecision.MaximumNativeBits;
        foreach (ref readonly var plane in planes)
        {
            token.ThrowIfCancellationRequested();
            Jpeg2000RowWriter.ValidatePlane(plane, layout.SampleCount, maximum);
        }

        paletteWorkspace = paletteWorkspace[..metadata.PaletteSampleCount];
        for (var column = 0; column < metadata.PaletteColumns; column++)
        {
            metadata.CopyPaletteColumn(column, paletteWorkspace[(column * metadata.PaletteEntries)..], token);
        }

        return new(metadata, layout, planes, samples.Slice(0, layout.SampleCount), paletteWorkspace, default, default);
    }

    /// <summary>Checks that the native coordinates came from the selected codestream and reduction.</summary>
    /// <param name="reduction">The requested wavelet reduction.</param>
    /// <param name="token">Cancels native layout discovery.</param>
    /// <exception cref="ArgumentException">The plane coordinates do not match the decoded layout at this reduction.</exception>
    private void ValidateRegistrationLayout(int reduction, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> storage = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var expected = _samples.IsWide
            ? Jpeg2000Decoder.GetWidePlanarInformation(_metadata.Codestream, storage, reduction, token)
            : Jpeg2000Decoder.GetPlanarInformation(_metadata.Codestream, storage, reduction, token);
        if (expected != _layout || !_planes.SequenceEqual(storage[..expected.Components]))
        {
            throw new ArgumentException("The supplied component planes and reference grid do not match the codestream at this reduction.", nameof(reduction));
        }
    }

    /// <summary>Resolves one native component with any registered positions and palette mapping.</summary>
    /// <param name="component">The native component index.</param>
    /// <param name="palette">The selected palette column, or empty for direct samples.</param>
    /// <param name="precision">The mapped sample precision.</param>
    /// <param name="y">The output row.</param>
    /// <returns>The native row and its horizontal placement.</returns>
    private Jpeg2000RowChannel CreateChannel(int component, ReadOnlySpan<long> palette, Jpeg2000SamplePrecision precision, int y)
    {
        ref readonly var plane = ref _planes[component];
        var axes = _grid.Active ? _grid.GetAxes(plane, _registrations[component]) : default;
        return Jpeg2000RowChannel.Create(_layout, plane, _samples, palette, precision, y, axes);
    }

    /// <summary>Validates the component routes and bounds before writing either destination.</summary>
    /// <param name="y">The zero-based reference row.</param>
    /// <param name="channels">The ordered colour channels.</param>
    /// <param name="destination">The packed output.</param>
    /// <param name="opacityChannel">The selected opacity channel, or -1 for none.</param>
    /// <param name="premultiplied">Whether to undo the associated opacity.</param>
    /// <param name="opacity">The exact mask output or an empty span.</param>
    /// <param name="token">Cancels copying.</param>
    /// <exception cref="ArgumentException">One row destination overlaps another or the channel list.</exception>
    private void CopyRowCore(int y, scoped ReadOnlySpan<int> channels, scoped Span<byte> destination, int opacityChannel, bool premultiplied, scoped Span<byte> opacity, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ValidateRow(y);
        ArgumentOutOfRangeException.ThrowIfLessThan(channels.Length, 1, nameof(channels));
        ArgumentOutOfRangeException.ThrowIfLessThan((long)destination.Length, (long)Size.Width * channels.Length, nameof(destination));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(opacityChannel, _metadata.Channels);
        foreach (var channel in channels)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(channel, nameof(channels));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, _metadata.Channels, nameof(channels));
        }

        destination = destination[..(Size.Width * channels.Length)];
        ValidateDestination(destination, nameof(destination));
        ValidateDestination(opacity, nameof(opacity));
        if (destination.Overlaps(opacity) || destination.Overlaps(MemoryMarshal.AsBytes(channels)) || opacity.Overlaps(MemoryMarshal.AsBytes(channels)))
        {
            throw new ArgumentException("The row destinations must not overlap one another or the channel list.", nameof(destination));
        }

        var alpha = opacityChannel < 0 ? default : GetChannel(opacityChannel, y);
        Jpeg2000RowWriter.Write(this, y, channels, destination, alpha, premultiplied, token);
        if (!opacity.IsEmpty)
        {
            Jpeg2000RowWriter.WriteSingle(alpha, opacity, 1, token);
        }
    }

    /// <summary>Validates both output spans before converting the row.</summary>
    /// <param name="y">The zero-based reference row.</param>
    /// <param name="layout">The logical colour channels and their interpretation.</param>
    /// <param name="destination">The packed output span.</param>
    /// <param name="opacityChannel">The selected opacity channel, or -1 when absent.</param>
    /// <param name="premultiplied">Whether to recover straight colour before conversion.</param>
    /// <param name="opacity">The exact opacity span or an empty span.</param>
    /// <param name="token">Cancels copying.</param>
    /// <exception cref="ArgumentException">The colour and opacity outputs overlap.</exception>
    private void CopyLumaChromaRowCore(
        int y,
        Jpeg2000LumaChromaLayout layout,
        scoped Span<byte> destination,
        int opacityChannel,
        bool premultiplied,
        scoped Span<byte> opacity,
        CancellationToken token)
    {
        destination = destination[..ValidateRedGreenBlueRow(y, destination, opacity, token)];
        var luma = GetChannel(layout.Luma, y);
        var blue = GetChannel(layout.BlueChroma, y);
        var red = GetChannel(layout.RedChroma, y);
        var alpha = opacityChannel < 0 ? default : GetChannel(opacityChannel, y);
        Jpeg2000LumaChromaRows.Write(new(luma, blue, red, alpha), layout.ColorSpace, destination, PackedRedGreenBlueSamples.PixelBytes, premultiplied, token);
        if (!opacity.IsEmpty)
        {
            Jpeg2000RowWriter.WriteSingle(alpha, opacity, 1, token);
        }
    }

    /// <summary>Resolves the selected native Lab sample routes and converts them to display bytes.</summary>
    /// <param name="y">The zero-based reference row.</param>
    /// <param name="layout">The selected colour channels, ranges and illuminant.</param>
    /// <param name="destination">The packed output span.</param>
    /// <param name="opacityChannel">The selected opacity channel, or -1 when absent.</param>
    /// <param name="premultiplied">Whether to recover straight colour before conversion.</param>
    /// <param name="opacity">The exact opacity span or an empty span.</param>
    /// <param name="token">Cancels copying.</param>
    private void CopyLabRowCore(int y, in Jpeg2000CieLabLayout layout, scoped Span<byte> destination, int opacityChannel, bool premultiplied, scoped Span<byte> opacity, CancellationToken token)
    {
        destination = destination[..ValidateRedGreenBlueRow(y, destination, opacity, token)];
        var channels = new Jpeg2000LabRowChannels(GetChannel(layout.Lightness, y), GetChannel(layout.A, y), GetChannel(layout.B, y), opacityChannel < 0 ? default : GetChannel(opacityChannel, y));
        Jpeg2000LabRows.Write(channels, layout, destination, PackedRedGreenBlueSamples.PixelBytes, premultiplied, token);
        if (!opacity.IsEmpty)
        {
            Jpeg2000RowWriter.WriteSingle(channels.Alpha, opacity, 1, token);
        }
    }

    /// <summary>Checks the row and output spans before converting to packed RGB.</summary>
    /// <param name="y">The zero-based reference row.</param>
    /// <param name="destination">The RGB output including any unused tail bytes.</param>
    /// <param name="opacity">The opacity output, or an empty span.</param>
    /// <param name="token">Cancels copying.</param>
    /// <returns>The number of bytes used by the RGB row.</returns>
    /// <exception cref="ArgumentException">The colour and opacity outputs overlap.</exception>
    private int ValidateRedGreenBlueRow(int y, scoped Span<byte> destination, scoped Span<byte> opacity, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ValidateRow(y);
        var length = (long)Size.Width * PackedRedGreenBlueSamples.PixelBytes;
        ArgumentOutOfRangeException.ThrowIfLessThan((long)destination.Length, length, nameof(destination));
        destination = destination[..(int)length];
        ValidateDestination(destination, nameof(destination));
        ValidateDestination(opacity, nameof(opacity));
        if (destination.Overlaps(opacity))
        {
            throw new ArgumentException("The colour and opacity outputs must not overlap.", nameof(destination));
        }

        return (int)length;
    }

    /// <summary>Checks the row before taking a component slice.</summary>
    /// <param name="y">The decoded reference row.</param>
    private void ValidateRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Size.Height);
    }

    /// <summary>Rejects aliases that could change a later sample while the row is written.</summary>
    /// <param name="destination">One destination row.</param>
    /// <param name="name">The destination parameter name.</param>
    /// <exception cref="ArgumentException">The row destination overlaps the decoded inputs.</exception>
    private void ValidateDestination(ReadOnlySpan<byte> destination, string name)
    {
        if (destination.Overlaps(_samples.Bytes) || destination.Overlaps(MemoryMarshal.AsBytes(_planes)) || destination.Overlaps(MemoryMarshal.AsBytes(_palette))
            || destination.Overlaps(MemoryMarshal.AsBytes(_registrations)))
        {
            throw new ArgumentException("Row destinations must not overlap the decoded inputs.", name);
        }
    }
}
