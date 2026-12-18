// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>The one to eight independent boolean streams carrying coefficient tokens.</summary>
internal ref struct Vp8TokenPartitions
{
    /// <summary>The number of bytes in a coefficient partition length.</summary>
    private const int LengthBytes = 3;

    /// <summary>The index of the third coefficient partition.</summary>
    private const int Third = 2;

    /// <summary>The index of the fourth coefficient partition.</summary>
    private const int Fourth = 3;

    /// <summary>The index of the fifth coefficient partition.</summary>
    private const int Fifth = 4;

    /// <summary>The index of the sixth coefficient partition.</summary>
    private const int Sixth = 5;

    /// <summary>The index of the seventh coefficient partition.</summary>
    private const int Seventh = 6;

    /// <summary>The first coefficient partition reader.</summary>
    private Vp8Boolean _first;

    /// <summary>The second coefficient partition reader.</summary>
    private Vp8Boolean _second;

    /// <summary>The third coefficient partition reader.</summary>
    private Vp8Boolean _third;

    /// <summary>The fourth coefficient partition reader.</summary>
    private Vp8Boolean _fourth;

    /// <summary>The fifth coefficient partition reader.</summary>
    private Vp8Boolean _fifth;

    /// <summary>The sixth coefficient partition reader.</summary>
    private Vp8Boolean _sixth;

    /// <summary>The seventh coefficient partition reader.</summary>
    private Vp8Boolean _seventh;

    /// <summary>The eighth coefficient partition reader.</summary>
    private Vp8Boolean _eighth;

    /// <summary>Opens the coefficient partitions for the active macroblock rows.</summary>
    /// <param name="data">The partition length table and its bounded payload.</param>
    /// <param name="count">The number of coefficient partitions.</param>
    /// <param name="rows">The number of reconstructed macroblock rows.</param>
    /// <returns>The readers for the row-interleaved partitions.</returns>
    /// <exception cref="InvalidDataException">The partition table or a partition is truncated.</exception>
    internal static Vp8TokenPartitions Open(ReadOnlySpan<byte> data, int count, int rows)
    {
        var offset = (count - 1) * LengthBytes;
        if (offset > data.Length)
        {
            throw new InvalidDataException("Truncated VP8 coefficient partition table.");
        }

        Vp8TokenPartitions partitions = default;
        for (var index = 0; index < count; index++)
        {
            var available = data.Length - offset;
            var length = index + 1 == count ? available : Vp8VideoTag.ReadUInt24(data[(index * LengthBytes)..]);
            if (length > available)
            {
                throw new InvalidDataException("VP8 coefficient partition exceeds its frame.");
            }

            if (index < rows)
            {
                Select(ref partitions, index) = Vp8Boolean.OpenVideoTokens(data.Slice(offset, length));
            }

            offset += length;
        }

        return partitions;
    }

    /// <summary>Returns the reader that resumes where the preceding row left it.</summary>
    /// <param name="partitions">The readers for the independent coefficient partitions.</param>
    /// <param name="index">The index within the corresponding table or partition list.</param>
    /// <returns>A reference to the reader for the selected coefficient partition.</returns>
    internal static ref Vp8Boolean Select(ref Vp8TokenPartitions partitions, int index)
    {
        switch (index)
        {
            case 0:
            {
                return ref partitions._first;
            }

            case 1:
            {
                return ref partitions._second;
            }

            case Third:
            {
                return ref partitions._third;
            }

            case Fourth:
            {
                return ref partitions._fourth;
            }

            case Fifth:
            {
                return ref partitions._fifth;
            }

            case Sixth:
            {
                return ref partitions._sixth;
            }

            case Seventh:
            {
                return ref partitions._seventh;
            }

            default:
            {
                return ref partitions._eighth;
            }
        }
    }
}
