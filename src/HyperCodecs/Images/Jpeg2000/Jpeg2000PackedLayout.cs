// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes tightly packed, interleaved unsigned JPEG 2000 source samples.</summary>
/// <param name="Size">The zero-origin image dimensions.</param>
/// <param name="Components">The number of components per pixel, from one to 32.</param>
/// <param name="BitsPerComponent">The precision of each component, from one to 38 bits.</param>
[DebuggerDisplay("{Size}, {Components} components of {BitsPerComponent} bits")]
public readonly record struct Jpeg2000PackedLayout(ImageSize Size, int Components, int BitsPerComponent);
