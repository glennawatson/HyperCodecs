// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Describes the stored images in a KTX file.</summary>
/// <param name="Size">The base image size, with a height of one for one-dimensional textures.</param>
/// <param name="Depth">The number of depth slices at the base level.</param>
/// <param name="LayerCount">The number of layers, or one for a non-array texture.</param>
/// <param name="FaceCount">The number of faces, or one for a non-cube texture.</param>
/// <param name="LevelCount">The number of stored mipmap levels.</param>
/// <param name="Version">The KTX container version.</param>
[System.Diagnostics.DebuggerDisplay("KtxTextureInfo: {ToString(),nq}")]
public readonly record struct KtxTextureInformation(ImageSize Size, int Depth, int LayerCount, int FaceCount, int LevelCount, int Version);
