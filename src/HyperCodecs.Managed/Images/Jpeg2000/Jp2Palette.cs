// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the compact per-component lookup tables used by JP2 palette rendering.</summary>
internal readonly ref struct Jp2Palette
{
    /// <summary>The packed contribution of one red sample.</summary>
    private const uint RedBit = 0x00000001;

    /// <summary>The packed contribution of one green sample.</summary>
    private const uint GreenBit = 0x00000100;

    /// <summary>The packed contribution of one blue sample.</summary>
    private const uint BlueBit = 0x00010000;

    /// <summary>The packed contribution of one opacity sample.</summary>
    private const uint AlphaBit = 0x01000000;

    /// <summary>Initializes a new instance of the <see cref="Jp2Palette"/> struct.</summary>
    /// <param name="routes">The routing information for each source component.</param>
    /// <param name="entries">The packed table, grouped by source component.</param>
    /// <param name="entryCount">The number of entries in each table.</param>
    /// <param name="alpha">The component supplying image-wide opacity, or -1.</param>
    /// <param name="premultiplied">Whether the packed result requires unpremultiplication.</param>
    /// <param name="supportsTransform">Whether the first three components provide canonical direct RGB.</param>
    private Jp2Palette(ReadOnlySpan<Jp2PaletteRoute> routes, ReadOnlySpan<uint> entries, int entryCount, int alpha, bool premultiplied, bool supportsTransform)
    {
        Routes = routes;
        Entries = entries;
        EntryCount = entryCount;
        AlphaComponent = alpha;
        Premultiplied = premultiplied;
        SupportsTransform = supportsTransform;
    }

    /// <summary>Gets the mapping information for each codestream component.</summary>
    internal ReadOnlySpan<Jp2PaletteRoute> Routes { get; }

    /// <summary>Gets the packed palette columns projected onto the output channels.</summary>
    internal ReadOnlySpan<uint> Entries { get; }

    /// <summary>Gets the number of table entries for each indexed component.</summary>
    internal int EntryCount { get; }

    /// <summary>Gets the opacity source component, or -1 for opaque output.</summary>
    internal int AlphaComponent { get; }

    /// <summary>Gets whether colour samples must be unpremultiplied.</summary>
    internal bool Premultiplied { get; }

    /// <summary>Gets whether RGB maps directly from the first three unsigned eight-bit components.</summary>
    internal bool SupportsTransform { get; }

    /// <summary>Gets whether no JP2 palette mapping is present.</summary>
    internal bool IsEmpty => EntryCount == 0;

    /// <summary>Validates the mapping and compiles the referenced columns once per JP2 image.</summary>
    /// <param name="boxes">The bounded palette and component mapping boxes.</param>
    /// <param name="channels">The colour and opacity associations after CMAP.</param>
    /// <param name="precisions">The sample range of each source component.</param>
    /// <param name="routes">Storage for the compiled component routes.</param>
    /// <param name="entries">Storage for the packed lookup tables.</param>
    /// <param name="token">Cancels palette compilation.</param>
    /// <returns>The per-component lookup and direct mapping.</returns>
    internal static Jp2Palette Compile(
        scoped Jp2PaletteBoxes boxes,
        Jp2Channels channels,
        scoped ReadOnlySpan<Jpeg2000SamplePrecision> precisions,
        Span<Jp2PaletteRoute> routes,
        Span<uint> entries,
        CancellationToken token)
    {
        boxes.ValidateChannels(precisions.Length, token);
        entries.Clear();
        for (var component = 0; component < routes.Length; component++)
        {
            routes[component] = new(precisions[component], 0, false);
        }

        var red = AddChannel(boxes, channels.Red, RedBit, routes, entries, channels.Premultiplied, token);
        var green = AddChannel(boxes, channels.Green, GreenBit, routes, entries, channels.Premultiplied, token);
        var blue = AddChannel(boxes, channels.Blue, BlueBit, routes, entries, channels.Premultiplied, token);
        var alpha = AddOpacity(boxes, channels, routes, entries, token);
        return new(routes, entries, boxes.EntryCount, alpha, channels.Premultiplied, IsCanonicalRedGreenBlue(red, green, blue, precisions));
    }

    /// <summary>Requires exact byte samples where the packed raster will subsequently enter an ICC tone curve.</summary>
    /// <param name="boxes">The validated palette and component mapping boxes.</param>
    /// <param name="channels">The colour and opacity associations after CMAP.</param>
    /// <param name="precisions">The sample range of each codestream component.</param>
    /// <exception cref="NotSupportedException">A required channel would lose precision before its ICC conversion.</exception>
    internal static void ValidateProfileInputs(Jp2PaletteBoxes boxes, Jp2Channels channels, ReadOnlySpan<Jpeg2000SamplePrecision> precisions)
    {
        if (!IsByteChannel(boxes, channels.Red, precisions) || !IsByteChannel(boxes, channels.Green, precisions) || !IsByteChannel(boxes, channels.Blue, precisions)
            || (channels.Premultiplied && !IsByteChannel(boxes, channels.Opacity - 1, precisions)))
        {
            throw new NotSupportedException("Restricted ICC conversion of JP2 palette colours requires unsigned eight-bit device samples.");
        }
    }

    /// <summary>Gets the compiled palette contribution for one component.</summary>
    /// <param name="component">The source component index.</param>
    /// <returns>The packed values at each possible palette entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<uint> Table(int component) => Entries.Slice(component * EntryCount, EntryCount);

    /// <summary>Checks the sample format of a logical palette channel.</summary>
    /// <param name="boxes">The palette and component mapping boxes.</param>
    /// <param name="channel">The logical colour or opacity channel.</param>
    /// <param name="precisions">The codestream component precisions.</param>
    /// <returns>Whether the channel can be stored without rounding.</returns>
    private static bool IsByteChannel(Jp2PaletteBoxes boxes, int channel, ReadOnlySpan<Jpeg2000SamplePrecision> precisions)
    {
        var source = boxes.GetChannel(channel, precisions.Length);
        return HasUnsignedByteSamples(boxes, source, precisions[source.Component]);
    }

    /// <summary>Checks the component order and precision required by the built-in inverse colour transform.</summary>
    /// <param name="red">The red source.</param>
    /// <param name="green">The green source.</param>
    /// <param name="blue">The blue source.</param>
    /// <param name="precisions">The per-component sample ranges.</param>
    /// <returns>Whether the transform can reconstruct these channels directly.</returns>
    private static bool IsCanonicalRedGreenBlue(Jpeg2000ChannelMapping red, Jpeg2000ChannelMapping green, Jpeg2000ChannelMapping blue, ReadOnlySpan<Jpeg2000SamplePrecision> precisions) =>
        red == new Jpeg2000ChannelMapping(0, -1) && green == new Jpeg2000ChannelMapping(1, -1)
        && blue == new Jpeg2000ChannelMapping(Jpeg2000Header.ColorComponents - 1, -1)
        && precisions[..Jpeg2000Header.ColorComponents].IndexOfAnyExcept(new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false)) < 0;

    /// <summary>Validates and registers the optional opacity source.</summary>
    /// <param name="boxes">The palette and component mapping.</param>
    /// <param name="channels">The logical output associations.</param>
    /// <param name="routes">The component routes being compiled.</param>
    /// <param name="entries">The combined lookup table.</param>
    /// <param name="token">Cancels palette compilation.</param>
    /// <returns>The source component index, or -1 for opaque output.</returns>
    /// <exception cref="InvalidDataException">The opacity channel is signed.</exception>
    private static int AddOpacity(Jp2PaletteBoxes boxes, Jp2Channels channels, Span<Jp2PaletteRoute> routes, Span<uint> entries, CancellationToken token)
    {
        if (channels.Opacity == 0)
        {
            return -1;
        }

        var source = boxes.GetChannel(channels.Opacity - 1, routes.Length);
        if (source.IsDirect ? routes[source.Component].Precision.Signed : boxes.IsSigned(source.Column))
        {
            throw new InvalidDataException("JP2 opacity channels must be unsigned.");
        }

        AddChannel(boxes, source, AlphaBit, routes, entries, channels.Premultiplied, token);
        return source.Component;
    }

    /// <summary>Registers the contribution of an associated logical channel.</summary>
    /// <param name="boxes">The palette and component mapping.</param>
    /// <param name="channel">The index of the logical channel.</param>
    /// <param name="multiplier">The packed output channel bit.</param>
    /// <param name="routes">The component routes being compiled.</param>
    /// <param name="entries">The combined lookup table.</param>
    /// <param name="premultiplied">Whether the rendering requires the exact unsigned eight-bit value.</param>
    /// <param name="token">Cancels palette compilation.</param>
    /// <returns>The source of the registered channel.</returns>
    private static Jpeg2000ChannelMapping AddChannel(Jp2PaletteBoxes boxes, int channel, uint multiplier, Span<Jp2PaletteRoute> routes, Span<uint> entries, bool premultiplied, CancellationToken token)
    {
        var source = boxes.GetChannel(channel, routes.Length);
        AddChannel(boxes, source, multiplier, routes, entries, premultiplied, token);
        return source;
    }

    /// <summary>Combines indexed and direct colour contributions independently for each component.</summary>
    /// <param name="boxes">The palette and component mapping.</param>
    /// <param name="source">The source of the channel being registered.</param>
    /// <param name="multiplier">The packed output channel bit.</param>
    /// <param name="routes">The component routes being compiled.</param>
    /// <param name="entries">The combined lookup table.</param>
    /// <param name="premultiplied">Whether the rendering requires the exact unsigned eight-bit value.</param>
    /// <param name="token">Cancels palette compilation.</param>
    /// <exception cref="NotSupportedException">A premultiplied sample cannot be represented in the eight-bit lookup.</exception>
    private static void AddChannel(Jp2PaletteBoxes boxes, Jpeg2000ChannelMapping source, uint multiplier, Span<Jp2PaletteRoute> routes, Span<uint> entries, bool premultiplied, CancellationToken token)
    {
        ref Jp2PaletteRoute route = ref routes[source.Component];
        if (premultiplied && !HasUnsignedByteSamples(boxes, source, route.Precision))
        {
            throw new NotSupportedException("Premultiplied JP2 palette channels require unsigned eight-bit samples.");
        }

        if (source.IsDirect)
        {
            route = route with { Direct = route.Direct | multiplier };
            return;
        }

        route = route with { Indexed = true };
        boxes.AddColumn(source.Column, multiplier, entries.Slice(source.Component * boxes.EntryCount, boxes.EntryCount), token);
    }

    /// <summary>Checks whether a projected channel uses the exact unsigned byte range.</summary>
    /// <param name="boxes">The palette and component mapping.</param>
    /// <param name="source">The selected channel.</param>
    /// <param name="precision">The source component precision.</param>
    /// <returns>Whether no rounding is needed to store its contribution.</returns>
    private static bool HasUnsignedByteSamples(Jp2PaletteBoxes boxes, Jpeg2000ChannelMapping source, Jpeg2000SamplePrecision precision) =>
        source.IsDirect
            ? precision == new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false)
            : !boxes.IsSigned(source.Column) && boxes.Precision(source.Column) == Jpeg2000SamplePrecision.ByteBits;
}
