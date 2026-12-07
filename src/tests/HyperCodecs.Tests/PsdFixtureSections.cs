// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The optional bodies of Photoshop fixture sections.</summary>
/// <param name="Palette">The colour mode data.</param>
/// <param name="Resources">The image resource blocks.</param>
/// <param name="Layers">The layer and mask data.</param>
internal readonly record struct PsdFixtureSections(ReadOnlyMemory<byte> Palette, ReadOnlyMemory<byte> Resources, ReadOnlyMemory<byte> Layers);
