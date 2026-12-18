// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Ktx;

/// <summary>The base dimensions and image counts of a KTX texture.</summary>
/// <param name="Width">The texture width.</param>
/// <param name="Height">The height, or zero for one-dimensional textures.</param>
/// <param name="Depth">The depth, or zero for one- and two-dimensional textures.</param>
/// <param name="Layers">The layer count, or zero for non-array textures.</param>
/// <param name="Faces">The number of cube faces, or one for non-cube textures.</param>
/// <param name="Levels">The number of stored mipmap levels.</param>
internal readonly record struct KtxShape(int Width, int Height, int Depth, int Layers, int Faces, int Levels)
{
    /// <summary>The number of images per cubemap.</summary>
    internal const int CubeFaces = 6;

    /// <summary>Gets the number of stored layers.</summary>
    internal int LayerCount => Math.Max(1, Layers);

    /// <summary>Validates the KTX texture type and mipmap count.</summary>
    /// <param name="width">The stored width.</param>
    /// <param name="height">The stored height.</param>
    /// <param name="depth">The stored depth.</param>
    /// <param name="layers">The stored layer count.</param>
    /// <param name="faces">The stored face count.</param>
    /// <param name="levels">The stored mipmap count, or zero to generate mipmaps.</param>
    /// <returns>The validated shape.</returns>
    /// <exception cref="InvalidDataException">The dimensions or face count do not form a valid texture.</exception>
    internal static KtxShape Read(uint width, uint height, uint depth, uint layers, uint faces, uint levels)
    {
        if (width == 0 || (height == 0 && depth != 0) || faces is not (1 or CubeFaces))
        {
            throw new InvalidDataException("Invalid KTX dimensions or face count.");
        }

        if (faces == CubeFaces && (width != height || depth != 0))
        {
            throw new InvalidDataException("KTX cube faces must be square and two-dimensional.");
        }

        if (levels > 1 + (uint)BitOperations.Log2(Math.Max(width, Math.Max(height, depth))))
        {
            throw new InvalidDataException("The KTX file declares too many mip levels for its dimensions.");
        }

        return new(KtxBounds.Index(width), KtxBounds.Index(height), KtxBounds.Index(depth), KtxBounds.Index(layers), (int)faces, (int)Math.Max(1U, levels));
    }

    /// <summary>Gets one subimage's dimensions at the given mipmap level.</summary>
    /// <param name="level">The zero-based mipmap level.</param>
    /// <returns>The dimensions at that level.</returns>
    internal ImageSize SizeAt(int level) => new(Math.Max(1, Width >> level), Math.Max(1, Height >> level));

    /// <summary>Gets the number of depth slices at the given level.</summary>
    /// <param name="level">The zero-based mipmap level.</param>
    /// <returns>The number of slices.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int SlicesAt(int level) => Math.Max(1, Depth >> level);

    /// <summary>Gets the number of layers, faces, and depth slices at a level.</summary>
    /// <param name="level">The zero-based mipmap level.</param>
    /// <returns>The total number of stored images.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ImagesAt(int level) => KtxBounds.Multiply(KtxBounds.Multiply(LayerCount, Faces), SlicesAt(level));

    /// <summary>Gets publicly visible texture information.</summary>
    /// <param name="version">The KTX version.</param>
    /// <returns>The normalized dimensions and counts.</returns>
    internal KtxTextureInformation Information(int version) => new(SizeAt(0), SlicesAt(0), LayerCount, Faces, Levels, version);

    /// <summary>Validates and maps normalized subimage coordinates to file order.</summary>
    /// <param name="image">The requested coordinates.</param>
    /// <param name="flipDepth">Whether logical depth order is reversed relative to file order.</param>
    /// <returns>The requested image's index within its stored mipmap.</returns>
    internal int Select(KtxSubimage image, bool flipDepth)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)image.Level, (uint)Levels, nameof(image));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)image.Layer, (uint)LayerCount, nameof(image));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)image.Face, (uint)Faces, nameof(image));
        var slices = SlicesAt(image.Level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)image.Slice, (uint)slices, nameof(image));
        var depth = flipDepth ? slices - 1 - image.Slice : image.Slice;
        var layerFace = KtxBounds.Add(KtxBounds.Multiply(image.Layer, Faces), image.Face);
        return KtxBounds.Add(KtxBounds.Multiply(layerFace, slices), depth);
    }
}
