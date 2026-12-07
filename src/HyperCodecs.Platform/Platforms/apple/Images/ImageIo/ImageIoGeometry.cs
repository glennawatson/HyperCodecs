// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>A Core Graphics rectangle using the 64-bit CGFloat ABI.</summary>
/// <param name="X">The horizontal origin.</param>
/// <param name="Y">The vertical origin.</param>
/// <param name="Width">The width in Quartz user units.</param>
/// <param name="Height">The height in Quartz user units.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct ImageIoGeometry(double X, double Y, double Width, double Height);
