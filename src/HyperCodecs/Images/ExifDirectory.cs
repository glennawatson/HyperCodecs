// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Identifies an image file directory in an Exif block.</summary>
public enum ExifDirectory
{
    /// <summary>The main image directory (IFD0).</summary>
    Primary = 0,

    /// <summary>The camera and capture metadata directory.</summary>
    Exif = 1,

    /// <summary>The geographic metadata directory.</summary>
    GlobalPositioningSystem = 2,

    /// <summary>The interoperability metadata directory.</summary>
    Interoperability = 3,

    /// <summary>The thumbnail image directory (IFD1).</summary>
    Thumbnail = 4,
}
