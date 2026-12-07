// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Mp4;

namespace HyperCodecs.Images.Avif;

/// <summary>Reads AVIF's ISO base media box hierarchy.</summary>
internal static class AvifBoxes
{
    /// <summary>The still image brand.</summary>
    internal const uint StillImageBrand = 0x61766966;

    /// <summary>The image sequence brand.</summary>
    internal const uint ImageSequenceBrand = 0x61766973;

    /// <summary>The metadata container.</summary>
    internal const uint Meta = 0x6D657461;

    /// <summary>The primary item identifier.</summary>
    internal const uint PrimaryItem = 0x7069746D;

    /// <summary>The item property container and association tables.</summary>
    internal const uint ItemProperties = 0x69707270;

    /// <summary>The indexed property definitions.</summary>
    internal const uint PropertyContainer = 0x6970636F;

    /// <summary>The item-to-property associations.</summary>
    internal const uint PropertyAssociation = 0x69706D61;

    /// <summary>The untransformed item dimensions.</summary>
    internal const uint SpatialExtents = 0x69737065;

    /// <summary>The clean aperture transformation.</summary>
    internal const uint CleanAperture = 0x636C6170;

    /// <summary>The rotation transformation.</summary>
    internal const uint Rotate = 0x69726F74;

    /// <summary>The number of brands examined between cancellation checks.</summary>
    private const int BrandsPerBatch = 4096;

    /// <summary>Checks the major and compatible brands for AVIF.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="cancellationToken">Cancels brand detection.</param>
    /// <returns>True if AVIF is declared as a major or compatible brand.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var position = 0;
        if (!Mp4Boxes.Next(source, ref position, source.Length, out var fileType) || fileType.Type != Mp4Boxes.Ftyp)
        {
            return false;
        }

        var brands = source[fileType.Start..fileType.End];
        if (brands.Length < Mp4Boxes.HeaderSize || brands.Length % sizeof(uint) != 0)
        {
            return false;
        }

        if (IsAvifBrand(BinaryPrimitives.ReadUInt32BigEndian(brands)))
        {
            return true;
        }

        return MatchesCompatibleBrand(brands[Mp4Boxes.HeaderSize..], cancellationToken);
    }

    /// <summary>Returns a child box, or an empty box when the optional type is absent.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="parent">The child's containing region.</param>
    /// <param name="type">The four-character box type.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    /// <returns>The first matching box or the default value.</returns>
    internal static Mp4Box Find(ReadOnlySpan<byte> source, Mp4Box parent, uint type, CancellationToken cancellationToken)
    {
        var position = parent.Start;
        while (position < parent.End)
        {
            var box = Next(source, ref position, parent.End, cancellationToken);
            if (box.Type == type)
            {
                return box;
            }
        }

        return default;
    }

    /// <summary>Reads a complete child and rejects partial box headers and payloads.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="position">The absolute offset, advanced past the child.</param>
    /// <param name="end">The exclusive end of the parent.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    /// <returns>The child and its content bounds.</returns>
    /// <exception cref="InvalidDataException">The child is truncated.</exception>
    internal static Mp4Box Next(ReadOnlySpan<byte> source, ref int position, int end, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Mp4Boxes.Next(source, ref position, end, out var box)
            ? box
            : throw new InvalidDataException("Truncated AVIF box.");
    }

    /// <summary>Returns a one-based entry from an item property container.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="container">The indexed property container.</param>
    /// <param name="index">The one-based property index.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    /// <returns>The selected property box.</returns>
    internal static Mp4Box GetProperty(ReadOnlySpan<byte> source, Mp4Box container, int index, CancellationToken cancellationToken)
    {
        var position = container.Start;
        for (var current = 1; current < index; current++)
        {
            _ = Next(source, ref position, container.End, cancellationToken);
        }

        return Next(source, ref position, container.End, cancellationToken);
    }

    /// <summary>Returns a required child box.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="parent">The child's containing region.</param>
    /// <param name="type">The required four-character box type.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    /// <returns>The first matching child.</returns>
    /// <exception cref="InvalidDataException">No child of that type exists.</exception>
    internal static Mp4Box Require(ReadOnlySpan<byte> source, Mp4Box parent, uint type, CancellationToken cancellationToken)
    {
        var box = Find(source, parent, type, cancellationToken);
        return box.Type != 0 ? box : throw new InvalidDataException("Missing required AVIF box.");
    }

    /// <summary>Checks a full box's version and flags before exposing its payload.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="box">The full box with version zero and no flags.</param>
    /// <returns>The payload region after the version and flags.</returns>
    /// <exception cref="InvalidDataException">The version or flags are not zero.</exception>
    internal static Mp4Box UnversionedContent(ReadOnlySpan<byte> source, Mp4Box box)
    {
        var reader = new AvifFields(source[box.Start..box.End]);
        if (reader.UInt32() != 0)
        {
            throw new InvalidDataException("Invalid AVIF full box version or flags.");
        }

        return box with { Start = box.Start + Mp4Boxes.FullBoxSize };
    }

    /// <summary>Scans aligned compatible brands with the platform's vectorized span search.</summary>
    /// <param name="brands">The four-byte brand codes, excluding the major brand and minor version.</param>
    /// <param name="cancellationToken">Cancels brand detection.</param>
    /// <returns>True if either AVIF brand is present.</returns>
    private static bool MatchesCompatibleBrand(ReadOnlySpan<byte> brands, CancellationToken cancellationToken)
    {
        var compatible = MemoryMarshal.Cast<byte, uint>(brands);
        var stillImage = BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(StillImageBrand) : StillImageBrand;
        var sequence = BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(ImageSequenceBrand) : ImageSequenceBrand;
        while (!compatible.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batchLength = Math.Min(compatible.Length, BrandsPerBatch);
            if (compatible[..batchLength].IndexOfAny(stillImage, sequence) >= 0)
            {
                return true;
            }

            compatible = compatible[batchLength..];
        }

        return false;
    }

    /// <summary>Tests for either registered AVIF brand.</summary>
    /// <param name="brand">The four-character brand code.</param>
    /// <returns>True for the still or sequence brand.</returns>
    private static bool IsAvifBrand(uint brand) => brand is StillImageBrand or ImageSequenceBrand;
}
