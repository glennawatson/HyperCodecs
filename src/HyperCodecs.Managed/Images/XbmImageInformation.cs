// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>The dimensions and cursor hotspot of an X11 bitmap.</summary>
/// <param name="Size">The bitmap dimensions in pixels.</param>
/// <param name="HotspotX">The horizontal hotspot coordinate, or -1 if it is absent.</param>
/// <param name="HotspotY">The vertical hotspot coordinate, or -1 if it is absent.</param>
[DebuggerDisplay("{Size}, hotspot ({HotspotX}, {HotspotY})")]
public readonly record struct XbmImageInformation(ImageSize Size, int HotspotX, int HotspotY);
