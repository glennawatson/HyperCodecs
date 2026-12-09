// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Djvu;

/// <summary>The stored DjVu page dimensions and the start of its remaining chunks.</summary>
/// <param name="Size">The dimensions before orientation is applied.</param>
/// <param name="LayerStart">The next absolute chunk offset.</param>
internal readonly record struct DjvuPageInformation(ImageSize Size, int LayerStart);
