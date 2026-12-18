// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Exif;

/// <summary>Stores the validated locations of the Exif directories.</summary>
/// <param name="Primary">The primary directory offset.</param>
/// <param name="Exif">The camera metadata directory offset.</param>
/// <param name="GlobalPositioningSystem">The geographic metadata directory offset.</param>
/// <param name="Interoperability">The interoperability directory offset.</param>
/// <param name="Thumbnail">The thumbnail directory offset.</param>
internal readonly record struct ExifDirectoryOffsets(uint Primary, uint Exif, uint GlobalPositioningSystem, uint Interoperability, uint Thumbnail)
{
    /// <summary>Looks up a directory offset, or zero if absent.</summary>
    /// <param name="directory">The directory to look up.</param>
    /// <returns>The directory offset.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The directory is not defined.</exception>
    internal uint GetOffset(ExifDirectory directory) => directory switch
    {
        ExifDirectory.Primary => Primary,
        ExifDirectory.Exif => Exif,
        ExifDirectory.GlobalPositioningSystem => GlobalPositioningSystem,
        ExifDirectory.Interoperability => Interoperability,
        ExifDirectory.Thumbnail => Thumbnail,
        _ => throw new ArgumentOutOfRangeException(nameof(directory)),
    };
}
