// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Gif;

/// <summary>A packed pixel with the same byte layout as a GIF colour table entry.</summary>
/// <param name="Red">The red channel.</param>
/// <param name="Green">The green channel.</param>
/// <param name="Blue">The blue channel.</param>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal readonly record struct GifRedGreenBlue24(byte Red, byte Green, byte Blue);
