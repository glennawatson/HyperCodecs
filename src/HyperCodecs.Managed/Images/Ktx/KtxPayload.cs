// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Ktx;

/// <summary>Locates a stored image or its containing compressed mipmap level.</summary>
/// <param name="Offset">The file offset of the payload.</param>
/// <param name="Length">The stored byte length.</param>
/// <param name="ExpandedLength">The byte length after level inflation.</param>
/// <param name="ImageOffset">The image offset within the expanded level.</param>
/// <param name="ImageLength">The image byte length.</param>
/// <param name="Scheme">The KTX 2 supercompression identifier, or none for direct storage.</param>
internal readonly record struct KtxPayload(
    int Offset,
    int Length,
    int ExpandedLength,
    int ImageOffset,
    int ImageLength,
    KtxSupercompression Scheme)
{
    /// <summary>Creates a payload that can be read directly without inflating the level.</summary>
    /// <param name="offset">The stored level offset.</param>
    /// <param name="imageOffset">The offset of the image within its level.</param>
    /// <param name="imageLength">The byte length of the image.</param>
    /// <returns>The directly accessible image payload.</returns>
    internal static KtxPayload Direct(int offset, int imageOffset, int imageLength) =>
        new(KtxBounds.Add(offset, imageOffset), imageLength, imageLength, 0, imageLength, KtxSupercompression.None);
}
