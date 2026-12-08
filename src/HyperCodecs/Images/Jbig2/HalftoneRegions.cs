// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Reads the halftone header and reconstructs the bitmap described by T.88 §§6.6 and 7.4.5.</summary>
internal static class HalftoneRegions
{
    /// <summary>The combined bytes in the grid dimensions, origin and step vector.</summary>
    private const int GridHeaderLength = sizeof(ulong) + sizeof(ulong) + sizeof(uint);

    /// <summary>The flag for the computed gray-scale skip mask.</summary>
    private const byte EnableSkip = 0x08;

    /// <summary>The internal pattern-combination operator.</summary>
    private const byte OperatorMask = 0x07;

    /// <summary>The offset of the internal pattern-combination operator.</summary>
    private const int OperatorShift = 4;

    /// <summary>The flag selecting a black region background.</summary>
    private const byte BlackBackground = 0x80;

    /// <summary>The amount of gray-scale scratch space kept on the stack.</summary>
    private const int StackBytes = 512;

    /// <summary>Reconstructs an immediate or intermediate halftone bitmap into a rental.</summary>
    /// <param name="payload">The complete halftone segment payload.</param>
    /// <param name="page">The page's external combination settings.</param>
    /// <param name="dictionary">The pattern dictionary referred to by the segment.</param>
    /// <param name="mode">The permitted recovery for an invalid pattern index.</param>
    /// <param name="token">Cancels decoding and composition.</param>
    /// <returns>The decoded region and its rental.</returns>
    /// <exception cref="InvalidDataException">The region or grid header is invalid, or the grid is far larger than the region.</exception>
    internal static RegionBitmap Decode(ReadOnlySpan<byte> payload, PageInformation page, in PatternDictionary dictionary, Jbig2PdfReadMode mode, CancellationToken token)
    {
        var region = GenericRegions.ReadHeader(payload, streamingLength: false, page, replaceRequired: false);
        var grid = ReadGrid(payload[SegmentPayloads.GenericHeaderLength..], region.Flags);
        if ((long)grid.Size.Width * grid.Size.Height > (long)region.Size.Width * region.Size.Height * Jbig2Limits.GridCellsPerPixel)
        {
            throw new InvalidDataException("The JBIG2 halftone grid is far larger than its region.");
        }

        var result = RegionBitmap.Rent(region);
        try
        {
            DecodeBitmap(payload[(SegmentPayloads.GenericHeaderLength + GridHeaderLength)..], grid, dictionary, result, mode, token);
            return result;
        }
        catch
        {
            result.Release();
            throw;
        }
    }

    /// <summary>Parses the grid from T.88 §7.4.5.1 and rejects forbidden flag combinations.</summary>
    /// <param name="source">The bytes following the halftone flags.</param>
    /// <param name="flags">The halftone-specific coding flags.</param>
    /// <returns>The dimensions, signed origins and unsigned rotation vector.</returns>
    /// <exception cref="InvalidDataException">The grid header, dimensions or flags are invalid.</exception>
    private static HalftoneGrid ReadGrid(ReadOnlySpan<byte> source, byte flags)
    {
        if (source.Length < GridHeaderLength)
        {
            throw new InvalidDataException("The JBIG2 halftone grid header is truncated.");
        }

        if (GetOperator(flags) > GenericRegions.Replace || (IsModifiedModifiedRead(flags) && (GetTemplate(flags) != 0 || (flags & EnableSkip) != 0)))
        {
            throw new InvalidDataException("The JBIG2 halftone region has invalid coding flags.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(source);
        var height = BinaryPrimitives.ReadUInt32BigEndian(source[sizeof(uint)..]);
        if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
        {
            throw new InvalidDataException("The JBIG2 halftone grid dimensions are invalid.");
        }

        var origin = source[sizeof(ulong)..];
        var step = origin[sizeof(ulong)..];
        return new(
            new((int)width, (int)height),
            BinaryPrimitives.ReadInt32BigEndian(origin),
            BinaryPrimitives.ReadInt32BigEndian(origin[sizeof(uint)..]),
            BinaryPrimitives.ReadUInt16BigEndian(step),
            BinaryPrimitives.ReadUInt16BigEndian(step[sizeof(ushort)..]));
    }

    /// <summary>Decodes the Gray-coded planes and draws the selected patterns onto the initialized region.</summary>
    /// <param name="data">The entropy-coded bitplanes.</param>
    /// <param name="grid">The position and size of the halftone gray-scale image.</param>
    /// <param name="dictionary">The packed patterns to place.</param>
    /// <param name="target">The halftone destination.</param>
    /// <param name="mode">The permitted recovery for an invalid pattern index.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The bitplanes cannot fit in one buffer.</exception>
    private static void DecodeBitmap(ReadOnlySpan<byte> data, in HalftoneGrid grid, in PatternDictionary dictionary, in RegionBitmap target, Jbig2PdfReadMode mode, CancellationToken token)
    {
        var flags = target.Region.Flags;
        var depth = (sizeof(uint) * PackedRegionRows.BytePixels) - BitOperations.LeadingZeroCount((uint)(dictionary.Count - 1));
        var planeLength = BilevelBitmap.GetLength(grid.Size);
        var planeCount = depth + (depth != 0 && (flags & EnableSkip) != 0 ? 1 : 0);
        if ((long)planeLength * planeCount > Array.MaxLength)
        {
            throw new InvalidDataException("The JBIG2 halftone bitplanes cannot fit in one buffer.");
        }

        var length = planeLength * planeCount;
        byte[]? rented = null;
        try
        {
            Span<byte> scratch = length <= StackBytes ? stackalloc byte[length] : (rented = ArrayPool<byte>.Shared.Rent(length)).AsSpan(0, length);
            var planes = scratch[..(depth * planeLength)];
            var work = new PlaneWorkspace(planes, scratch[planes.Length..], planeLength);
            ReadPlanes(data, grid, dictionary.Size, target.Region, work, token);
            target.Pixels.Fill((flags & BlackBackground) != 0 ? byte.MaxValue : (byte)0);
            HalftoneComposition.Draw(grid, dictionary, target, new(planes, planeLength, GetOperator(flags)), mode, token);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Dispatches the coded bitplanes with the skip mask required by the arithmetic variant.</summary>
    /// <param name="data">The coded grayscale values.</param>
    /// <param name="grid">The gray-scale grid geometry.</param>
    /// <param name="pattern">The size of one dictionary pattern.</param>
    /// <param name="region">The target region geometry and flags.</param>
    /// <param name="work">The packed bitplanes and optional skip bitmap.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadPlanes(
        ReadOnlySpan<byte> data,
        in HalftoneGrid grid,
        ImageSize pattern,
        GenericRegion region,
        scoped PlaneWorkspace work,
        CancellationToken token)
    {
        if (IsModifiedModifiedRead(region.Flags))
        {
            HalftonePlanes.DecodeModifiedModifiedRead(data, grid.Size, work.Planes, work.PlaneLength, token);
            return;
        }

        if (work.Planes.IsEmpty)
        {
            return;
        }

        if (!work.Skip.IsEmpty)
        {
            HalftoneComposition.WriteSkipMask(grid, pattern, region.Size, work.Skip, token);
        }

        HalftonePlanes.DecodeArithmetic(data, grid.Size, GetTemplate(region.Flags), work.Skip, work.Planes, work.PlaneLength, token);
    }

    /// <summary>Tests whether the gray-scale values use doubly modified read.</summary>
    /// <param name="flags">The halftone coding flags.</param>
    /// <returns>Whether the doubly modified read bit is set.</returns>
    private static bool IsModifiedModifiedRead(byte flags) => (flags & SegmentPayloads.ModifiedModifiedReadFlag) != 0;

    /// <summary>Selects the arithmetic template from the halftone flags.</summary>
    /// <param name="flags">The halftone coding flags.</param>
    /// <returns>The template number.</returns>
    private static int GetTemplate(byte flags) => (flags >> 1) & SegmentPayloads.TemplateMask;

    /// <summary>Selects the operator used between pattern instances and the region.</summary>
    /// <param name="flags">The halftone coding flags.</param>
    /// <returns>The internal combination operator.</returns>
    private static byte GetOperator(byte flags) => (byte)((flags >> OperatorShift) & OperatorMask);

    /// <summary>Writable bitplanes and skip storage backed by one contiguous buffer.</summary>
    /// <param name="planes">The successive bitplanes.</param>
    /// <param name="skip">The optional skip bitmap.</param>
    /// <param name="planeLength">The packed bytes of one plane.</param>
    private readonly ref struct PlaneWorkspace(Span<byte> planes, Span<byte> skip, int planeLength)
    {
        /// <summary>Gets the writable packed bitplanes.</summary>
        internal Span<byte> Planes { get; } = planes;

        /// <summary>Gets the optional packed skip bitmap.</summary>
        internal Span<byte> Skip { get; } = skip;

        /// <summary>Gets the byte count for one plane.</summary>
        internal int PlaneLength { get; } = planeLength;
    }
}
