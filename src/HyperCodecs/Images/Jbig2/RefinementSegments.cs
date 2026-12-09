// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes generic refinement segments against an intermediate bitmap or the current page.</summary>
internal static class RefinementSegments
{
    /// <summary>The refinement flag for the compact template.</summary>
    private const byte Compact = 0x01;

    /// <summary>The refinement flag for typical-line prediction.</summary>
    private const byte Typical = 0x02;

    /// <summary>Refines an auxiliary bitmap or takes a snapshot of the live page for direct refinement.</summary>
    /// <param name="segment">The refinement segment descriptor.</param>
    /// <param name="source">The source containing the segment and its references.</param>
    /// <param name="page">The current page's metadata.</param>
    /// <param name="pixels">The current page pixels.</param>
    /// <param name="auxiliary">The available intermediate bitmaps.</param>
    /// <param name="cancellationToken">Cancels refinement.</param>
    /// <returns>The decoded region bitmap and its rental.</returns>
    internal static RegionBitmap Decode(
        in Jbig2Segment segment,
        ReadOnlySpan<byte> source,
        PageInformation page,
        scoped ref Jbig2PagePixels pixels,
        scoped ref AuxiliaryRegions auxiliary,
        CancellationToken cancellationToken)
    {
        ValidateReferences(segment);
        var data = source.Slice(segment.DataOffset, segment.DataLength);
        var region = GenericRegions.ReadHeader(data, streamingLength: false, page, replaceRequired: segment.ReferenceCount == 0);
        var settings = ParseSettings(region.Flags, ref data);
        var reference = segment.ReferenceCount == 0
            ? pixels.Snapshot(region, cancellationToken)
            : auxiliary.Take(SegmentHeaders.GetReference(source, segment, 0));
        try
        {
            ValidateGeometry(region, reference.Region);
            return DecodeRefined(data, region, reference.Pixels, settings, cancellationToken);
        }
        finally
        {
            reference.Release();
        }
    }

    /// <summary>Checks the number of reference segments allowed for a refinement.</summary>
    /// <param name="segment">The refinement segment descriptor.</param>
    /// <exception cref="InvalidDataException">The refinement has an invalid number of references.</exception>
    private static void ValidateReferences(in Jbig2Segment segment)
    {
        if (segment.ReferenceCount > 1 || (segment.Type == SegmentPayloads.IntermediateRefinement && segment.ReferenceCount == 0))
        {
            throw new InvalidDataException("The JBIG2 refinement segment has an invalid number of references.");
        }
    }

    /// <summary>Parses the settings after the generic region header.</summary>
    /// <param name="flags">The refinement flags byte.</param>
    /// <param name="data">The region payload, advanced to the arithmetic data.</param>
    /// <returns>The chosen refinement template and prediction options.</returns>
    /// <exception cref="InvalidDataException">The segment uses reserved refinement flags.</exception>
    private static RefinementSettings ParseSettings(byte flags, ref ReadOnlySpan<byte> data)
    {
        if ((flags & ~(Compact | Typical)) != 0)
        {
            throw new InvalidDataException("The JBIG2 refinement flags contain reserved bits.");
        }

        data = data[SegmentPayloads.GenericHeaderLength..];
        return RefinementBitmaps.ReadSettings(ref data, (flags & Compact) != 0, (flags & Typical) != 0);
    }

    /// <summary>Checks that a refinement uses the same destination and operator as its intermediate bitmap.</summary>
    /// <param name="region">The refinement region.</param>
    /// <param name="reference">The referenced region.</param>
    /// <exception cref="InvalidDataException">The two region headers describe incompatible placements.</exception>
    private static void ValidateGeometry(GenericRegion region, GenericRegion reference)
    {
        if ((region with { Flags = reference.Flags }) != reference)
        {
            throw new InvalidDataException("The JBIG2 refinement geometry differs from its reference.");
        }
    }

    /// <summary>Creates a fresh arithmetic context set and decodes the refined bitmap.</summary>
    /// <param name="data">The arithmetic-coded pixels.</param>
    /// <param name="region">The region and its geometry.</param>
    /// <param name="reference">The packed reference bitmap.</param>
    /// <param name="settings">The template and prediction options.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The refined bitmap and its rental.</returns>
    private static RegionBitmap DecodeRefined(
        ReadOnlySpan<byte> data,
        GenericRegion region,
        ReadOnlySpan<byte> reference,
        RefinementSettings settings,
        CancellationToken cancellationToken)
    {
        // Only cancellation can interrupt the refinement, and a rental that is not returned to the pool is simply replaced later.
        var decoder = new ArithmeticDecoder(data);
        var bitmap = RegionBitmap.Rent(region);
        Span<byte> contexts = stackalloc byte[RefinementBitmaps.ContextCount];
        contexts.Clear();
        RefinementBitmaps.Decode(ref decoder, new(region.Size, region.Size, 0, 0), settings, bitmap.Pixels, reference, contexts, cancellationToken);
        return bitmap;
    }
}
