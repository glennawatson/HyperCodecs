// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Exif;

/// <summary>The bounded data or strip layout of an Exif thumbnail.</summary>
/// <param name="Jpeg">The JPEG stream for a compressed thumbnail.</param>
/// <param name="StripOffsets">The strip offsets for an uncompressed thumbnail.</param>
/// <param name="StripLengths">The strip lengths for an uncompressed thumbnail.</param>
internal readonly record struct ExifThumbnail(ReadOnlyMemory<byte> Jpeg, ExifField StripOffsets, ExifField StripLengths);
