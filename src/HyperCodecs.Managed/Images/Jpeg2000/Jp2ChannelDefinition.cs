// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads colour associations and image-wide opacity from JP2 CDEF (T.800 I.5.3.6).</summary>
internal static class Jp2ChannelDefinition
{
    /// <summary>The number of bytes in one channel description.</summary>
    private const int DescriptionSize = sizeof(ushort) + sizeof(ushort) + sizeof(ushort);

    /// <summary>The channel type for a sample that is already applied to its associated colours.</summary>
    private const int PremultipliedOpacity = 2;

    /// <summary>Assigns components to the channels of an RGBA8 image under the JP2 rules.</summary>
    /// <param name="source">The complete CDEF payload.</param>
    /// <param name="colors">The number of colours required by COLR.</param>
    /// <param name="components">The number of channels after component mapping, at most 255.</param>
    /// <param name="token">Cancels channel validation.</param>
    /// <returns>The direct colour and opacity mapping.</returns>
    /// <exception cref="InvalidDataException">A described component or required colour is missing or invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jp2Channels Read(ReadOnlySpan<byte> source, int colors, int components, CancellationToken token) =>
        Read(source, colors, components, false, token);

    /// <summary>Assigns components to the channels of an RGBA8 image.</summary>
    /// <param name="source">The complete CDEF payload.</param>
    /// <param name="colors">The number of colours required by COLR.</param>
    /// <param name="components">The number of channels after component mapping, at most 255.</param>
    /// <param name="jph">Whether the JPH channel rules of T.814 D.6 apply.</param>
    /// <param name="token">Cancels channel validation.</param>
    /// <returns>The direct colour and opacity mapping.</returns>
    /// <exception cref="InvalidDataException">A described component or required colour is missing or invalid.</exception>
    internal static Jp2Channels Read(ReadOnlySpan<byte> source, int colors, int components, bool jph, CancellationToken token)
    {
        Span<byte> storage = stackalloc byte[Jpeg2000Header.ColorComponents];
        return ReadMapping(source, components, storage[..colors], jph, token);
    }

    /// <summary>Maps ordered device colours to zero-based channels and resolves shared opacity.</summary>
    /// <param name="source">The complete CDEF payload.</param>
    /// <param name="components">The logical channel count, at most 255.</param>
    /// <param name="channels">Destination indexed by the selected colour space's device channel order.</param>
    /// <param name="token">Cancels channel validation.</param>
    /// <returns>The first three lanes and the shared opacity association.</returns>
    /// <exception cref="InvalidDataException">A described channel or required colour is invalid or missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jp2Channels ReadMapping(ReadOnlySpan<byte> source, int components, Span<byte> channels, CancellationToken token) =>
        ReadMapping(source, components, channels, false, token);

    /// <summary>Maps ordered device colours to zero-based channels for a JP2, JPX or JPH wrapper.</summary>
    /// <param name="source">The complete CDEF payload.</param>
    /// <param name="components">The logical channel count, at most 255.</param>
    /// <param name="channels">Destination indexed by the selected colour space's device channel order.</param>
    /// <param name="jph">Whether application-defined channels and repeated colours are allowed (T.814 D.6.2 and D.6.3).</param>
    /// <param name="token">Cancels channel validation.</param>
    /// <returns>The first three lanes and the shared opacity association.</returns>
    /// <exception cref="InvalidDataException">A described channel or required colour is invalid or missing.</exception>
    internal static Jp2Channels ReadMapping(ReadOnlySpan<byte> source, int components, Span<byte> channels, bool jph, CancellationToken token)
    {
        var count = ReadCount(source);
        channels.Clear();
        Span<byte> seen = stackalloc byte[byte.MaxValue];
        seen[..components].Clear();
        var opacity = default(OpacityDescription);
        var distinct = 0;
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            var entry = GetEntry(source, index);

            // T.814 D.6.3: an application-defined channel's association is not a colour number, so it is not range checked.
            var description = ReadDescription(jph && entry.Kind == Jpeg2000ChannelKind.ApplicationDefined ? entry with { Association = ushort.MaxValue } : entry, channels.Length, components);
            ref var visited = ref seen[description.Channel - 1];
            distinct += 1 - visited;
            visited = 1;
            opacity = Assign(description, channels, opacity, jph);
        }

        if (distinct != components || channels.Contains((byte)0))
        {
            throw new InvalidDataException("The JP2 channel definition does not describe all channels and required colours.");
        }

        return BuildChannels(components, channels, opacity);
    }

    /// <summary>Validates the channel definition count before reading records (T.800 I.5.3.6).</summary>
    /// <param name="source">The CDEF payload.</param>
    /// <returns>The number of complete records.</returns>
    /// <exception cref="InvalidDataException">The length does not match the count.</exception>
    internal static int ReadCount(ReadOnlySpan<byte> source)
    {
        if (source.Length < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JP2 channel definition table.");
        }

        var count = BinaryPrimitives.ReadUInt16BigEndian(source);
        return count != 0 && source.Length == sizeof(ushort) + (count * DescriptionSize)
            ? count
            : throw new InvalidDataException("Invalid JP2 channel definition length.");
    }

    /// <summary>Reads one native channel definition without restricting the colour space or opacity topology.</summary>
    /// <param name="source">The bounded CDEF payload.</param>
    /// <param name="index">The zero-based record index, already checked against the count.</param>
    /// <returns>The original channel type and association.</returns>
    internal static Jpeg2000ChannelDefinition GetEntry(ReadOnlySpan<byte> source, int index)
    {
        var data = source[(sizeof(ushort) + (index * DescriptionSize))..];
        return new(
            BinaryPrimitives.ReadUInt16BigEndian(data),
            (Jpeg2000ChannelKind)BinaryPrimitives.ReadUInt16BigEndian(data[sizeof(ushort)..]),
            BinaryPrimitives.ReadUInt16BigEndian(data[sizeof(uint)..]));
    }

    /// <summary>Reads one bounded description and validates its channel and colour indices.</summary>
    /// <param name="entry">The native channel description.</param>
    /// <param name="colors">The colourspace's number of colours.</param>
    /// <param name="components">The available component count.</param>
    /// <returns>The channel description using a one-based component index.</returns>
    /// <exception cref="InvalidDataException">An index is out of range.</exception>
    private static Description ReadDescription(Jpeg2000ChannelDefinition entry, int colors, int components)
    {
        var (channel, type, association) = entry;
        if (channel >= components || (association > colors && association != ushort.MaxValue))
        {
            throw new InvalidDataException("A JP2 channel or colour index is outside its declared range.");
        }

        return new((byte)(channel + 1), (ushort)type, association);
    }

    /// <summary>Records the meaning of one channel for the selected colourspace.</summary>
    /// <param name="description">The validated channel and association indices.</param>
    /// <param name="colors">The one-based colour component indices collected so far.</param>
    /// <param name="opacity">The opacity collected so far.</param>
    /// <param name="jph">Whether JPH channel rules apply.</param>
    /// <returns>The updated opacity description.</returns>
    /// <exception cref="InvalidDataException">A required colour is assigned twice outside JPH or a type is reserved.</exception>
    private static OpacityDescription Assign(Description description, Span<byte> colors, OpacityDescription opacity, bool jph)
    {
        switch (description.Type)
        {
            case 0 when description.Association is > 0 and < ushort.MaxValue:
            {
                AssignColor(ref colors[description.Association - 1], description.Channel, jph);
                return opacity;
            }

            case 1 or PremultipliedOpacity when description.Association != ushort.MaxValue:
            {
                return AssignOpacity(description, colors.Length, opacity);
            }

            case 0 or 1 or PremultipliedOpacity or ushort.MaxValue:
            {
                return opacity;
            }

            case (ushort)Jpeg2000ChannelKind.ApplicationDefined when jph:
            {
                // T.814 D.6.3: the meaning belongs to the application, so the channel is not displayed.
                return opacity;
            }

            default:
            {
                throw new InvalidDataException("Reserved JP2 channel type.");
            }
        }
    }

    /// <summary>Records the channel that supplies one colour.</summary>
    /// <param name="colour">The colour's one-based channel slot.</param>
    /// <param name="channel">The one-based channel.</param>
    /// <param name="jph">Whether several channels may share a colour (T.814 D.6.2), in which case the first is displayed.</param>
    /// <exception cref="InvalidDataException">A JP2 or JPX colour is assigned twice.</exception>
    private static void AssignColor(ref byte colour, byte channel, bool jph)
    {
        if (colour == 0)
        {
            colour = channel;
            return;
        }

        if (!jph)
        {
            throw new InvalidDataException("A JP2 colour has more than one channel definition.");
        }
    }

    /// <summary>Combines several colour associations for the same opacity channel.</summary>
    /// <param name="description">The new opacity association.</param>
    /// <param name="colors">The number of colours in the output.</param>
    /// <param name="previous">The previously assigned opacity, if any.</param>
    /// <returns>One opacity channel with all applicable colour associations.</returns>
    /// <exception cref="NotSupportedException">The file assigns different opacities to different colour channels.</exception>
    private static OpacityDescription AssignOpacity(Description description, int colors, OpacityDescription previous)
    {
        if (previous.Channel != 0 && (previous.Channel != description.Channel || previous.Type != description.Type))
        {
            throw new NotSupportedException("Distinct JP2 colour opacities cannot be represented by one RGBA8 alpha channel.");
        }

        var mask = description.Association == 0 ? (1 << colors) - 1 : 1 << (description.Association - 1);
        return new(description.Channel, description.Type, previous.Mask | mask);
    }

    /// <summary>Builds the output channel map after checking that any opacity applies image-wide.</summary>
    /// <param name="components">The available component count.</param>
    /// <param name="channels">The mapped channels, converted in place to zero-based indices.</param>
    /// <param name="opacity">The optional opacity definition.</param>
    /// <returns>The colour and opacity mapping.</returns>
    /// <exception cref="NotSupportedException">Opacity applies to only part of the output colour.</exception>
    private static Jp2Channels BuildChannels(int components, Span<byte> channels, OpacityDescription opacity)
    {
        if (opacity.Channel != 0 && opacity.Mask != (1 << channels.Length) - 1)
        {
            throw new NotSupportedException("Partial JP2 colour opacity cannot be represented by one RGBA8 alpha channel.");
        }

        foreach (ref var channel in channels)
        {
            channel--;
        }

        var first = channels[0];
        var second = channels.Length > 1 ? channels[1] : first;
        var third = channels.Length >= Jpeg2000Header.ColorComponents ? channels[Jpeg2000Header.ColorComponents - 1] : second;
        return new(components, first, second, third, opacity.Channel, opacity.Type == PremultipliedOpacity);
    }

    /// <summary>One component and its interpretation from a CDEF record.</summary>
    /// <param name="Channel">The one-based component index.</param>
    /// <param name="Type">The CDEF type.</param>
    /// <param name="Association">The CDEF colour association.</param>
    private readonly record struct Description(byte Channel, ushort Type, ushort Association);

    /// <summary>Tracks which colours share a supported opacity channel.</summary>
    /// <param name="Channel">The one-based opacity component index.</param>
    /// <param name="Type">The CDEF opacity type.</param>
    /// <param name="Mask">The colour associations of that channel.</param>
    private readonly record struct OpacityDescription(byte Channel, ushort Type, int Mask);
}
