// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Describes one BC7 layout in ARB_texture_compression_bptc Table.M.</summary>
/// <param name="Subsets">The number of endpoint pairs.</param>
/// <param name="PartitionBits">The width of the partition number.</param>
/// <param name="RotationBits">The width of the alpha channel rotation.</param>
/// <param name="SelectionBits">The width of the index selection flag.</param>
/// <param name="ColorBits">The width of each RGB component.</param>
/// <param name="AlphaBits">The width of the alpha component, or zero for opaque.</param>
/// <param name="EndpointsPerSharedLowBit">Zero if absent, one if per endpoint, or two if shared.</param>
/// <param name="PrimaryBits">The width of a primary index.</param>
/// <param name="SecondaryBits">The width of a secondary index.</param>
internal readonly record struct DdsBc7Mode(
    int Subsets,
    int PartitionBits,
    int RotationBits,
    int SelectionBits,
    int ColorBits,
    int AlphaBits,
    int EndpointsPerSharedLowBit,
    int PrimaryBits,
    int SecondaryBits)
{
    /// <summary>The number of fields in each row of the table.</summary>
    private const int Fields = 9;

    /// <summary>Gets Table.M, with the P-bit columns combined into the sharing factor.</summary>
    private static ReadOnlySpan<byte> Modes =>
    [
        0x03, 0x04, 0, 0, 0x04, 0, 1, 0x03, 0,
        0x02, 0x06, 0, 0, 0x06, 0, 0x02, 0x03, 0,
        0x03, 0x06, 0, 0, 0x05, 0, 0, 0x02, 0,
        0x02, 0x06, 0, 0, 0x07, 0, 1, 0x02, 0,
        1, 0, 0x02, 1, 0x05, 0x06, 0, 0x02, 0x03,
        1, 0, 0x02, 0, 0x07, 0x08, 0, 0x02, 0x02,
        1, 0, 0, 0, 0x07, 0x07, 1, 0x04, 0,
        0x02, 0x06, 0, 0, 0x05, 0x05, 1, 0x02, 0,
    ];

    /// <summary>Reads the widths for the mode identified by the first set bit.</summary>
    /// <param name="mode">The position of that bit in the first byte.</param>
    /// <returns>The mode layout.</returns>
    internal static DdsBc7Mode Get(int mode)
    {
        var fields = Modes.Slice(mode * Fields, Fields);
        const int SubsetColumn = 0;
        const int PartitionColumn = 1;
        const int RotationColumn = 2;
        const int SelectionColumn = 3;
        const int ColorColumn = 4;
        const int AlphaColumn = 5;
        const int PBitColumn = 6;
        const int PrimaryColumn = 7;
        const int SecondaryColumn = 8;
        return new(
            fields[SubsetColumn],
            fields[PartitionColumn],
            fields[RotationColumn],
            fields[SelectionColumn],
            fields[ColorColumn],
            fields[AlphaColumn],
            fields[PBitColumn],
            fields[PrimaryColumn],
            fields[SecondaryColumn]);
    }
}
