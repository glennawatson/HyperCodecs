// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>The directory words that distinguish ICO and CUR files.</summary>
/// <param name="Type">The ICO or CUR file type.</param>
/// <param name="Value1">The plane count for ICO or the horizontal hotspot position for CUR.</param>
/// <param name="Value2">The pixel depth for ICO or the vertical hotspot position for CUR.</param>
internal readonly record struct WindowsIconDirectoryFields(ushort Type, ushort Value1, ushort Value2);
