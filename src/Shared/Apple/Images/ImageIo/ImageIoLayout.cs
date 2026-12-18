// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>How a bitmap stores its samples.</summary>
/// <param name="Flags">The bitmap flags that change the bytes.</param>
/// <param name="BitsPerComponent">The bits of one component.</param>
/// <param name="BitsPerPixel">The bits of one pixel.</param>
/// <param name="ColorModel">The model of the color space.</param>
[DebuggerDisplay("ImageIoLayout: {Flags} {BitsPerComponent} {BitsPerPixel}")]
internal readonly record struct ImageIoLayout(uint Flags, ulong BitsPerComponent, ulong BitsPerPixel, int ColorModel);
