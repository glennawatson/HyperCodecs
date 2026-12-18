// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>The image resources relevant to interpreting the stored composite.</summary>
/// <param name="TransparentIndex">The transparent palette entry, or -1.</param>
/// <param name="HasNamedChannels">Whether the file identifies the extra channels as saved selections.</param>
/// <param name="HasMergedImage">Whether the document saved a real composite.</param>
internal readonly record struct PsdResources(int TransparentIndex, bool HasNamedChannels, bool HasMergedImage)
{
    /// <summary>The transparent palette entry resource.</summary>
    private const ushort TransparencyIndex = 0x0417;

    /// <summary>The version info resource includes the merged-image flag.</summary>
    private const ushort VersionInformation = 0x0421;

    /// <summary>Explicit identifiers of the saved alpha selections.</summary>
    private const ushort AlphaIdentifiers = 0x041D;

    /// <summary>Reads the resources that describe the merged image.</summary>
    /// <param name="source">The image resource section body.</param>
    /// <param name="cancellationToken">Cancels between resource blocks.</param>
    /// <returns>The composite metadata.</returns>
    internal static PsdResources Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var resources = new PsdResources(-1, false, true);
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var signature = BinaryPrimitives.ReadUInt32BigEndian(PsdSections.Take(ref source, sizeof(uint)));
            var identifier = BinaryPrimitives.ReadUInt16BigEndian(PsdSections.Take(ref source, sizeof(ushort)));
            SkipName(ref source);
            var data = PsdSections.Read(ref source, large: false);
            _ = PsdSections.Take(ref source, (uint)data.Length & 1);
            if (signature == PsdSections.ImageResourceSignature)
            {
                resources = Apply(resources, identifier, data, cancellationToken);
            }
        }

        return resources;
    }

    /// <summary>Skips the Pascal name, padded to an even number of bytes.</summary>
    /// <param name="source">Bytes starting with the size byte.</param>
    private static void SkipName(ref ReadOnlySpan<byte> source)
    {
        var nameLength = PsdSections.Take(ref source, 1)[0];
        _ = PsdSections.Take(ref source, (uint)nameLength + (1U - ((uint)nameLength & 1)));
    }

    /// <summary>Captures the few resource values needed for composite pixels.</summary>
    /// <param name="resources">The metadata collected so far.</param>
    /// <param name="identifier">The resource identifier.</param>
    /// <param name="data">The resource body.</param>
    /// <param name="cancellationToken">Cancels reading resource values.</param>
    /// <returns>The metadata including the resource.</returns>
    private static PsdResources Apply(PsdResources resources, ushort identifier, ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        if (identifier == TransparencyIndex && data.Length == sizeof(ushort))
        {
            return resources with { TransparentIndex = BinaryPrimitives.ReadUInt16BigEndian(data) };
        }

        if (identifier == VersionInformation && data.Length > sizeof(uint))
        {
            return resources with { HasMergedImage = data[sizeof(uint)] != 0 };
        }

        return identifier == AlphaIdentifiers ? resources with { HasNamedChannels = AllChannelsIdentified(data, cancellationToken) } : resources;
    }

    /// <summary>Distinguishes saved selections from an implicit alpha plane.</summary>
    /// <param name="source">The sequence of channel identifiers.</param>
    /// <param name="cancellationToken">Cancels between identifiers.</param>
    /// <returns>Whether the block is nonempty and contains only selection identifiers.</returns>
    private static bool AllChannelsIdentified(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (source.IsEmpty)
        {
            return false;
        }

        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BinaryPrimitives.ReadUInt32BigEndian(PsdSections.Take(ref source, sizeof(uint))) == 0)
            {
                return false;
            }
        }

        return true;
    }
}
