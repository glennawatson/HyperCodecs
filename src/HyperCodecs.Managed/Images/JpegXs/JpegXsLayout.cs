// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The picture, tables and first slice of a JPEG XS codestream.</summary>
/// <param name="Picture">The picture header.</param>
/// <param name="Tables">The table locations.</param>
/// <param name="SlicesOffset">The byte offset of the first slice.</param>
internal readonly record struct JpegXsLayout(JpegXsPicture Picture, JpegXsTables Tables, int SlicesOffset);
