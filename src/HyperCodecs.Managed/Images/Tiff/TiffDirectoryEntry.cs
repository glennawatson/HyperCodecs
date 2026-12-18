// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>A TIFF directory entry with its value slot interpreted in file order.</summary>
/// <param name="Tag">The field identifier.</param>
/// <param name="FieldType">The type identifier of each value.</param>
/// <param name="Count">The number of values in the field.</param>
/// <param name="ValueOrOffset">The slot word, used as a file offset for out-of-line values.</param>
internal readonly record struct TiffDirectoryEntry(ushort Tag, TiffFieldType FieldType, ulong Count, ulong ValueOrOffset);
