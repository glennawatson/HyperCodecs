// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>The dimensions and active point of a Windows cursor image.</summary>
/// <param name="Size">The visible dimensions in pixels.</param>
/// <param name="HotspotX">The active point's column, measured from the left edge.</param>
/// <param name="HotspotY">The active point's row, measured from the top edge.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height} at ({HotspotX}, {HotspotY})")]
public readonly record struct CursorFrame(ImageSize Size, int HotspotX, int HotspotY);
