// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Names the declarations and optional cursor hotspot in an X11 bitmap.</summary>
/// <param name="Name">The ASCII C identifier shared by the declarations.</param>
/// <param name="HotspotX">The zero-based horizontal coordinate, or -1 to omit it.</param>
/// <param name="HotspotY">The zero-based vertical coordinate, or -1 to omit it.</param>
[DebuggerDisplay("{Name}, hotspot ({HotspotX}, {HotspotY})")]
public readonly record struct XbmEncodeOptions(string Name, int HotspotX, int HotspotY);
