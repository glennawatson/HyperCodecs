// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads bounded PCLR and CMAP payloads (T.800 I.5.3.4 and I.5.3.5).</summary>
internal readonly ref struct Jp2PaletteBoxes
{
    /// <summary>The fixed PCLR header before its precision descriptors.</summary>
    internal const int HeaderBytes = sizeof(ushort) + sizeof(byte);

    /// <summary>The size of one CMPi, MTYPi and PCOLi description.</summary>
    internal const int MappingBytes = sizeof(ushort) + sizeof(byte) + sizeof(byte);

    /// <summary>The maximum number of entries in a PCLR box.</summary>
    internal const int MaximumEntries = 1024;

    /// <summary>The maximum palette precision in Table I.13.</summary>
    private const int MaximumPrecision = 38;

    /// <summary>The sign flag in a palette column descriptor.</summary>
    private const int Signed = 0x80;

    /// <summary>The channel mapping descriptors in logical channel order.</summary>
    private readonly ReadOnlySpan<byte> _mapping;

    /// <summary>The palette column precision descriptors.</summary>
    private readonly ReadOnlySpan<byte> _descriptors;

    /// <summary>The wire-format palette cells, in entry order.</summary>
    private readonly ReadOnlySpan<byte> _cells;

    /// <summary>Initializes a new instance of the <see cref="Jp2PaletteBoxes"/> struct.</summary>
    /// <param name="mapping">The component mapping table.</param>
    /// <param name="descriptors">The palette column precisions.</param>
    /// <param name="cells">The palette values in entry order.</param>
    /// <param name="entryCount">The number of palette entries.</param>
    private Jp2PaletteBoxes(ReadOnlySpan<byte> mapping, ReadOnlySpan<byte> descriptors, ReadOnlySpan<byte> cells, int entryCount)
    {
        _mapping = mapping;
        _descriptors = descriptors;
        _cells = cells;
        EntryCount = entryCount;
    }

    /// <summary>Gets the number of entries in the palette or zero when JP2 has no palette.</summary>
    internal int EntryCount { get; }

    /// <summary>Gets the number of native palette columns.</summary>
    internal int ColumnCount => _descriptors.Length;

    /// <summary>Gets the number of channels explicitly described in CMAP.</summary>
    internal int MappingCount => _mapping.Length / MappingBytes;

    /// <summary>Validates the presence and dimensions of both mapping boxes.</summary>
    /// <param name="palette">The PCLR box payload, or empty when absent.</param>
    /// <param name="mapping">The CMAP box payload, or empty when absent.</param>
    /// <returns>The paired metadata, or the default value for direct channels.</returns>
    /// <exception cref="InvalidDataException">The boxes do not form a complete palette and map.</exception>
    internal static Jp2PaletteBoxes Create(ReadOnlySpan<byte> palette, ReadOnlySpan<byte> mapping)
    {
        if (palette.IsEmpty && mapping.IsEmpty)
        {
            return default;
        }

        if (palette.Length < HeaderBytes || mapping.IsEmpty || mapping.Length % MappingBytes != 0)
        {
            throw new InvalidDataException("JP2 requires a complete palette and component mapping together.");
        }

        var descriptors = ReadDescriptors(palette, out var count);
        var cells = palette[(HeaderBytes + descriptors.Length)..];
        if (cells.Length != count * RowBytes(descriptors))
        {
            throw new InvalidDataException("The JP2 palette entry data does not match its dimensions.");
        }

        return new(mapping, descriptors, cells, count);
    }

    /// <summary>Checks every mapping, even channels that will not be rendered.</summary>
    /// <param name="components">The number of codestream components.</param>
    /// <param name="token">Cancels validation.</param>
    internal void ValidateChannels(int components, CancellationToken token)
    {
        for (var channel = 0; channel < MappingCount; channel++)
        {
            token.ThrowIfCancellationRequested();
            _ = GetChannel(channel, components);
        }
    }

    /// <summary>Reads the source component and palette column for one logical channel.</summary>
    /// <param name="channel">The zero-based channel index in CMAP.</param>
    /// <param name="components">The number of codestream components.</param>
    /// <returns>The direct or indexed source channel.</returns>
    /// <exception cref="InvalidDataException">The component, mapping type or palette column is invalid.</exception>
    internal Jpeg2000ChannelMapping GetChannel(int channel, int components)
    {
        var entry = _mapping[(channel * MappingBytes)..];
        var component = BinaryPrimitives.ReadUInt16BigEndian(entry);
        var column = entry[MappingBytes - 1];
        if (component >= components)
        {
            throw new InvalidDataException("A JP2 channel maps to a nonexistent component.");
        }

        return entry[sizeof(ushort)] switch
        {
            0 when column == 0 => new(component, -1),
            1 when column < _descriptors.Length => new(component, column),
            _ => throw new InvalidDataException("Invalid JP2 component mapping type or palette column."),
        };
    }

    /// <summary>Checks whether a palette column stores signed samples.</summary>
    /// <param name="column">The zero-based palette column.</param>
    /// <returns>Whether its description contains the sign flag.</returns>
    internal bool IsSigned(int column) => (_descriptors[column] & Signed) != 0;

    /// <summary>Gets the number of effective bits in a palette sample.</summary>
    /// <param name="column">The zero-based palette column.</param>
    /// <returns>The number of bits including the sign bit, if present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Precision(int column) => GetPrecision(_descriptors[column]);

    /// <summary>Copies one native palette column, preserving signed samples and depths up to 38 bits.</summary>
    /// <param name="column">The already validated palette column.</param>
    /// <param name="destination">One slot for each palette entry.</param>
    /// <param name="token">Cancels palette decoding.</param>
    internal void CopyColumn(int column, Span<long> destination, CancellationToken token)
    {
        var stride = RowBytes(_descriptors);
        var offset = RowBytes(_descriptors[..column]);
        var bits = Precision(column);
        var signed = IsSigned(column);
        if (bits == Jpeg2000SamplePrecision.ByteBits)
        {
            Jpeg2000BytePaletteColumn.Copy(_cells[offset..], destination, stride, signed ? Signed : 0, token);
            return;
        }

        var bytes = BytesPerSample(bits);
        var sign = signed ? 1UL << (bits - 1) : 0;
        var maximum = (1UL << bits) - 1;
        for (var entry = 0; entry < destination.Length; entry++)
        {
            token.ThrowIfCancellationRequested();
            var value = ReadCell(_cells.Slice(offset, bytes), maximum);
            destination[entry] = (long)(value ^ sign) - (long)sign;
            offset += stride;
        }
    }

    /// <summary>Compiles one projected palette column into packed RGBA contributions.</summary>
    /// <param name="column">The zero-based palette column.</param>
    /// <param name="multiplier">Repeats the sample into the relevant packed channels.</param>
    /// <param name="table">The contributions for the column's source component.</param>
    /// <param name="token">Cancels compiling the lookup table.</param>
    internal void AddColumn(int column, uint multiplier, Span<uint> table, CancellationToken token)
    {
        var stride = RowBytes(_descriptors);
        var offset = RowBytes(_descriptors[..column]);
        var bits = Precision(column);
        var bytes = BytesPerSample(bits);
        var sign = IsSigned(column) ? 1UL << (bits - 1) : 0;
        var maximum = (1UL << bits) - 1;
        for (var entry = 0; entry < table.Length; entry++)
        {
            token.ThrowIfCancellationRequested();
            var cell = _cells.Slice(offset, bytes);
            table[entry] |= ScaleSample(cell, maximum, sign) * multiplier;
            offset += stride;
        }
    }

    /// <summary>Reads and bounds the precision descriptors from the palette header.</summary>
    /// <param name="palette">The palette with at least the fixed header bytes.</param>
    /// <param name="count">The validated entry count.</param>
    /// <returns>One precision descriptor per column.</returns>
    /// <exception cref="InvalidDataException">A dimension is invalid or the descriptors are truncated.</exception>
    private static ReadOnlySpan<byte> ReadDescriptors(ReadOnlySpan<byte> palette, out int count)
    {
        count = BinaryPrimitives.ReadUInt16BigEndian(palette);
        var columns = palette[sizeof(ushort)];
        if (count is 0 or > MaximumEntries || columns == 0 || palette.Length < HeaderBytes + columns)
        {
            throw new InvalidDataException("Invalid JP2 palette dimensions.");
        }

        return palette.Slice(HeaderBytes, columns);
    }

    /// <summary>Unpacks a big-endian sample and maps its full range to RGBA8.</summary>
    /// <param name="cell">The complete padded palette value.</param>
    /// <param name="maximum">The largest unsigned sample at this precision.</param>
    /// <param name="sign">The sign bit or zero for an unsigned sample.</param>
    /// <returns>The rounded eight-bit sample.</returns>
    /// <exception cref="InvalidDataException">The value uses the reserved padding bits.</exception>
    private static uint ScaleSample(ReadOnlySpan<byte> cell, ulong maximum, ulong sign)
    {
        var value = ReadCell(cell, maximum);
        return (uint)((((value ^ sign) * byte.MaxValue) + (maximum >> 1)) / maximum);
    }

    /// <summary>Reads the exact wire bits of a palette cell, which has zero padding even when signed.</summary>
    /// <param name="cell">The complete padded palette value.</param>
    /// <param name="maximum">The largest value using only bits at the declared precision.</param>
    /// <returns>The raw magnitude or two's-complement bits without padding.</returns>
    /// <exception cref="InvalidDataException">Reserved high bits are set.</exception>
    private static ulong ReadCell(ReadOnlySpan<byte> cell, ulong maximum)
    {
        ulong value = 0;
        foreach (var next in cell)
        {
            value = (value << Jpeg2000SamplePrecision.ByteBits) | next;
        }

        if (value > maximum)
        {
            throw new InvalidDataException("A JP2 palette value has nonzero padding bits.");
        }

        return value;
    }

    /// <summary>Gets the combined size of a group of palette columns within each entry.</summary>
    /// <param name="descriptors">The encoded column precisions.</param>
    /// <returns>The combined byte size.</returns>
    /// <exception cref="InvalidDataException">A column precision uses a reserved value.</exception>
    private static int RowBytes(ReadOnlySpan<byte> descriptors)
    {
        var bytes = 0;
        foreach (var descriptor in descriptors)
        {
            var bits = GetPrecision(descriptor);
            if (bits > MaximumPrecision)
            {
                throw new InvalidDataException("A JP2 palette column has a reserved sample depth.");
            }

            bytes += BytesPerSample(bits);
        }

        return bytes;
    }

    /// <summary>Gets the precision from a PCLR column descriptor.</summary>
    /// <param name="descriptor">The encoded precision and sign.</param>
    /// <returns>The sample bit count.</returns>
    private static int GetPrecision(byte descriptor) => (descriptor & (Signed - 1)) + 1;

    /// <summary>Rounds a column precision up to a whole number of bytes.</summary>
    /// <param name="bits">The column's effective precision.</param>
    /// <returns>The column's wire-format byte count.</returns>
    private static int BytesPerSample(int bits) => ((bits - 1) / Jpeg2000SamplePrecision.ByteBits) + 1;
}
