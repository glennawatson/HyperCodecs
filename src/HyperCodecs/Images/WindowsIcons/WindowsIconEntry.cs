// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>An image described by an ICO or CUR directory entry.</summary>
/// <param name="Size">The visible dimensions, excluding any mask.</param>
/// <param name="Value1">The ICO plane count or CUR horizontal hotspot.</param>
/// <param name="Value2">The ICO bit depth or CUR vertical hotspot.</param>
/// <param name="Offset">The payload offset from the beginning of the file.</param>
/// <param name="Length">The payload length in bytes.</param>
internal readonly record struct WindowsIconEntry(ImageSize Size, ushort Value1, ushort Value2, int Offset, int Length);
