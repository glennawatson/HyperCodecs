// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Ktx;

/// <summary>A selected image's layout and its location in a KTX file.</summary>
/// <param name="Texture">The dimensions and image counts of the complete texture.</param>
/// <param name="Size">The selected image dimensions.</param>
/// <param name="Format">The stored texel layout.</param>
/// <param name="Transform">The coordinates and channel presentation.</param>
/// <param name="RowStride">The selected image's stored row length.</param>
/// <param name="Payload">The stored bytes holding the image.</param>
/// <param name="BigEndian">Whether uncompressed multibyte samples are big-endian.</param>
internal readonly record struct KtxLayout(
    KtxTextureInformation Texture,
    ImageSize Size,
    KtxPixelFormat Format,
    KtxTransform Transform,
    int RowStride,
    KtxPayload Payload,
    bool BigEndian);
