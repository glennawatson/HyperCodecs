// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The padded reconstruction planes of a standalone 4:2:0 VP8 keyframe.</summary>
internal readonly ref struct Vp8Planes
{
    /// <summary>Initializes a new instance of the <see cref="Vp8Planes"/> struct.</summary>
    /// <param name="storage">The complete planar buffer.</param>
    /// <param name="stride">The padded luma stride.</param>
    /// <param name="rows">The padded luma height.</param>
    internal Vp8Planes(Span<byte> storage, int stride, int rows)
    {
        var lumaLength = stride * rows;
        var chromaLength = (stride >> 1) * (rows >> 1);
        LumaStride = stride;
        LumaRows = rows;
        Luma = storage[..lumaLength];
        ChromaBlue = storage.Slice(lumaLength, chromaLength);
        ChromaRed = storage.Slice(lumaLength + chromaLength, chromaLength);
    }

    /// <summary>Gets the reconstructed luma samples.</summary>
    internal Span<byte> Luma { get; }

    /// <summary>Gets the reconstructed U samples.</summary>
    internal Span<byte> ChromaBlue { get; }

    /// <summary>Gets the reconstructed V samples.</summary>
    internal Span<byte> ChromaRed { get; }

    /// <summary>Gets the padded luma row length.</summary>
    internal int LumaStride { get; }

    /// <summary>Gets the padded luma row count.</summary>
    internal int LumaRows { get; }

    /// <summary>Gets the padded chroma row length.</summary>
    internal int ChromaStride => LumaStride >> 1;
}
