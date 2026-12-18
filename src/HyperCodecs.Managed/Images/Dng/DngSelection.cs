// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images.Dng;

/// <summary>Identifies the primary raw and rendered directories in a Digital Negative.</summary>
/// <param name="Root">The file's root directory location and TIFF byte order.</param>
/// <param name="Versions">The validated specification and compatibility versions.</param>
/// <param name="RawOffset">The raw or full-resolution sensor directory offset.</param>
/// <param name="Preview">The largest primary rendered preview.</param>
internal readonly record struct DngSelection(TiffDirectoryHeader Root, DngVersions Versions, ulong RawOffset, DngPreviewLocation Preview)
{
    /// <summary>The TIFF photometric value for grayscale previews.</summary>
    internal const ulong Grayscale = 1;

    /// <summary>The TIFF photometric value for red-green-blue previews.</summary>
    internal const ulong RedGreenBlue = 2;

    /// <summary>The TIFF photometric value for luma and chroma previews.</summary>
    internal const ulong LumaChroma = 6;

    /// <summary>The TIFF-EP photometric value for color filter arrays.</summary>
    internal const ulong ColorFilterArray = 32_803;

    /// <summary>The Digital Negative photometric value for linear raw.</summary>
    internal const ulong LinearRaw = 34_892;

    /// <summary>The highest supported backward compatibility version, 1.6.0.0.</summary>
    private const uint MaximumBackwardVersion = 0x01060000;

    /// <summary>The mask for the first two version octets.</summary>
    private const uint MajorMinorMask = 0xFFFF0000;

    /// <summary>Finds the raw image and the largest primary preview.</summary>
    /// <param name="source">The complete encoded TIFF-based Digital Negative.</param>
    /// <param name="cancellationToken">Cancels TIFF directory discovery.</param>
    /// <returns>The raw and preview directory locations, or a zero offset for an absent image.</returns>
    internal static DngSelection Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = TiffDirectoryReader.ReadHeader(source);
        var root = new DngDirectory(source, header, header.FirstDirectoryOffset, cancellationToken);
        var versions = ReadVersions(root);
        var selection = new DngSelection(header, versions, 0, default);
        selection = SelectDirectory(root, selection);
        selection = SelectChildren(root, selection, cancellationToken);
        return root.NextOffset == 0 ? selection : ReadMainChain(root, selection, cancellationToken);
    }

    /// <summary>Reads an image's stored columns and rows.</summary>
    /// <param name="directory">The raw or rendered image directory.</param>
    /// <returns>The dimensions in the file's row and column order.</returns>
    internal static ImageSize ReadSize(DngDirectory directory) =>
        new(directory.ReadPositive(DngTags.Width, 0), directory.ReadPositive(DngTags.Height, 0));

    /// <summary>Reads a four-byte DNG version in specification order, independent of TIFF byte order.</summary>
    /// <param name="field">A DNGVersion or DNGBackwardVersion field.</param>
    /// <returns>The four version components packed with the major component in the high byte.</returns>
    /// <exception cref="InvalidDataException">The version field is missing or malformed.</exception>
    internal static uint ReadVersion(DngField field)
    {
        if (field.Type != TiffFieldType.Byte || field.Count != sizeof(uint) || field.Data[0] == 0)
        {
            throw new InvalidDataException("Invalid or missing Digital Negative version.");
        }

        return BinaryPrimitives.ReadUInt32BigEndian(field.Data);
    }

    /// <summary>Gets the two version numbers after checking backward compatibility.</summary>
    /// <param name="root">The TIFF root directory.</param>
    /// <returns>The writing version and the minimum required reading version.</returns>
    /// <exception cref="InvalidDataException">The compatibility version exceeds the writing version.</exception>
    /// <exception cref="NotSupportedException">The file requires a newer version of the DNG specification.</exception>
    private static DngVersions ReadVersions(DngDirectory root)
    {
        var version = ReadVersion(root.Find(DngTags.Version));
        var backwardField = root.Find(DngTags.BackwardVersion);
        var backward = backwardField.Count == 0 ? version & MajorMinorMask : ReadVersion(backwardField);
        if (backward > version)
        {
            throw new InvalidDataException("Digital Negative compatibility version exceeds the file version.");
        }

        if (backward > MaximumBackwardVersion)
        {
            throw new NotSupportedException("The Digital Negative file requires a newer specification.");
        }

        return new(version, backward);
    }

    /// <summary>Walks any TIFF main-chain images after the root directory.</summary>
    /// <param name="root">The TIFF root directory.</param>
    /// <param name="selection">The images found in the root and its children.</param>
    /// <param name="cancellationToken">Cancels directory traversal.</param>
    /// <returns>The selection after considering every later main-chain image.</returns>
    /// <exception cref="InvalidDataException">The next-directory pointers contain a cycle.</exception>
    private static DngSelection ReadMainChain(DngDirectory root, DngSelection selection, CancellationToken cancellationToken)
    {
        var visited = new HashSet<ulong> { root.Offset };
        var offset = root.NextOffset;
        while (offset != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!visited.Add(offset))
            {
                throw new InvalidDataException("The Digital Negative contains a directory cycle.");
            }

            var directory = new DngDirectory(root.Source, root.Header, offset, cancellationToken);
            selection = SelectDirectory(directory, selection);
            selection = SelectChildren(directory, selection, cancellationToken);
            offset = directory.NextOffset;
        }

        return selection;
    }

    /// <summary>Reads the child images listed in SubIFDs, not the unrelated EXIF or global positioning system directories.</summary>
    /// <param name="parent">The directory containing the SubIFDs field.</param>
    /// <param name="selection">The images selected before examining these children.</param>
    /// <param name="cancellationToken">Cancels traversal of the SubIFDs field.</param>
    /// <returns>The selection after considering the direct child image directories.</returns>
    /// <exception cref="InvalidDataException">A child pointer refers to its parent or the root directory.</exception>
    private static DngSelection SelectChildren(DngDirectory parent, DngSelection selection, CancellationToken cancellationToken)
    {
        var children = parent.Find(DngTags.SubImageFileDirectories);
        for (var index = 0; index < children.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = children.ReadUnsigned(index);
            if (offset == parent.Offset || offset == selection.Root.FirstDirectoryOffset)
            {
                throw new InvalidDataException("The Digital Negative contains a circular child directory.");
            }

            var child = new DngDirectory(parent.Source, parent.Header, offset, cancellationToken);
            selection = SelectDirectory(child, selection);
        }

        return selection;
    }

    /// <summary>Uses the first full-resolution raw image and the largest primary rendered preview.</summary>
    /// <param name="directory">The image directory being considered.</param>
    /// <param name="selection">The images selected so far.</param>
    /// <returns>The selection, revised when this directory contains a better candidate.</returns>
    private static DngSelection SelectDirectory(DngDirectory directory, in DngSelection selection)
    {
        var subfile = directory.ReadScalar(DngTags.NewSubfileType, 0);
        var photometric = directory.ReadScalar(DngTags.Photometric, 0);
        if (subfile == 0 && photometric is ColorFilterArray or LinearRaw && selection.RawOffset == 0)
        {
            return selection with { RawOffset = directory.Offset };
        }

        if (subfile != 1 || photometric is not (Grayscale or RedGreenBlue or LumaChroma))
        {
            return selection;
        }

        var size = ReadSize(directory);
        return (long)size.Width * size.Height > selection.Preview.Area
            ? selection with { Preview = new(directory.Offset, size) }
            : selection;
    }
}
