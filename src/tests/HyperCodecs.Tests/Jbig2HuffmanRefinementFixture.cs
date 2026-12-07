// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>A fixture and its independently computed packed PDF raster.</summary>
/// <param name="Page">The embedded JBIG2 segments.</param>
/// <param name="Pixels">The expected PDF samples.</param>
/// <param name="Size">The expected dimensions.</param>
internal readonly record struct Jbig2HuffmanRefinementFixture(byte[] Page, byte[] Pixels, ImageSize Size);
