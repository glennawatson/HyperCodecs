// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>Reads composite transparency flags without decoding the layer records.</summary>
internal static class PsdLayers
{
    /// <summary>The alternate signature used by PSB layer tags.</summary>
    private const uint LargeSignature = 0x38423634;

    /// <summary>The merged transparency flag for eight-bit composites.</summary>
    private const uint MergedTransparency = 0x4D74726E;

    /// <summary>The merged transparency flag for 16-bit composites.</summary>
    private const uint MergedTransparency16 = 0x4D743136;

    /// <summary>The merged transparency flag for 32-bit composites.</summary>
    private const uint MergedTransparency32 = 0x4D743332;

    /// <summary>The tagged layer information for 16-bit documents.</summary>
    private const uint Layers16 = 0x4C723136;

    /// <summary>The tagged layer information for 32-bit documents.</summary>
    private const uint Layers32 = 0x4C723332;

    /// <summary>The tagged layer information for other documents.</summary>
    private const uint Layers = 0x4C617972;

    /// <summary>Gets the PSB layer keys whose length occupies eight bytes.</summary>
    private static ReadOnlySpan<uint> WideLayerTags =>
    [
        Layers, Layers16, Layers32, MergedTransparency, MergedTransparency16, MergedTransparency32,
        0x4C4D736B, 0x416C7068, 0x464D736B, 0x6C6E6B32, 0x46456964, 0x46586964, 0x50785344,
    ];

    /// <summary>Reads just the layer count and document-wide tags relevant to merged alpha.</summary>
    /// <param name="source">The layer and mask section body.</param>
    /// <param name="large">Whether the document uses PSB lengths.</param>
    /// <param name="cancellationToken">Cancels between layer tags.</param>
    /// <returns>The classification of the first extra composite plane.</returns>
    internal static PsdLayerTransparency ReadTransparency(ReadOnlySpan<byte> source, bool large, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.IsEmpty)
        {
            return PsdLayerTransparency.Unspecified;
        }

        var layerInformation = PsdSections.Read(ref source, large);
        var transparency = ReadCount(layerInformation);
        if (source.IsEmpty || transparency == PsdLayerTransparency.Merged)
        {
            return transparency;
        }

        _ = PsdSections.Read(ref source, large: false);
        return ReadTags(source, large, transparency, cancellationToken);
    }

    /// <summary>Interprets a layer count without reading the records it precedes.</summary>
    /// <param name="source">The layer information block.</param>
    /// <returns>The transparency classification.</returns>
    private static PsdLayerTransparency ReadCount(ReadOnlySpan<byte> source)
    {
        if (source.IsEmpty)
        {
            return PsdLayerTransparency.Unspecified;
        }

        var count = BinaryPrimitives.ReadInt16BigEndian(PsdSections.Take(ref source, sizeof(short)));
        return count switch
        {
            < 0 => PsdLayerTransparency.Merged,
            > 0 => PsdLayerTransparency.Opaque,
            _ => PsdLayerTransparency.Unspecified,
        };
    }

    /// <summary>Checks tagged layer information and flags for merged transparency.</summary>
    /// <param name="source">The document-wide layer tags.</param>
    /// <param name="large">Whether the document uses PSB lengths.</param>
    /// <param name="transparency">The result from the primary layer count.</param>
    /// <param name="cancellationToken">Cancels between tags.</param>
    /// <returns>The merged transparency classification.</returns>
    /// <exception cref="InvalidDataException">A layer tag has an invalid signature.</exception>
    private static PsdLayerTransparency ReadTags(ReadOnlySpan<byte> source, bool large, PsdLayerTransparency transparency, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Some writers pad document-wide tags to four bytes rather than two.
            if (source[0] == 0)
            {
                source = source[1..];
                continue;
            }

            var signature = BinaryPrimitives.ReadUInt32BigEndian(PsdSections.Take(ref source, sizeof(uint)));
            var key = BinaryPrimitives.ReadUInt32BigEndian(PsdSections.Take(ref source, sizeof(uint)));
            if (signature is not (PsdSections.ImageResourceSignature or LargeSignature))
            {
                throw new InvalidDataException("Invalid Photoshop layer tag signature.");
            }

            var data = PsdSections.Read(ref source, large && WideLayerTags.Contains(key));
            _ = PsdSections.Take(ref source, (uint)data.Length & 1);
            transparency = ApplyTag(transparency, key, data);
            if (transparency == PsdLayerTransparency.Merged)
            {
                return transparency;
            }
        }

        return transparency;
    }

    /// <summary>Applies a document-level merged alpha marker or alternate layer count.</summary>
    /// <param name="transparency">The classification from the preceding tags.</param>
    /// <param name="key">The tag identifier.</param>
    /// <param name="data">The tag body.</param>
    /// <returns>The transparency classification.</returns>
    private static PsdLayerTransparency ApplyTag(PsdLayerTransparency transparency, uint key, ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<uint> merged = [MergedTransparency, MergedTransparency16, MergedTransparency32];
        if (merged.Contains(key))
        {
            return PsdLayerTransparency.Merged;
        }

        ReadOnlySpan<uint> layers = [Layers, Layers16, Layers32];
        return layers.Contains(key) && !data.IsEmpty ? ReadCount(data) : transparency;
    }
}
