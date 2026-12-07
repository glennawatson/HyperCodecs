// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>The embedded page, its global bytes and expected PDF samples.</summary>
/// <param name="Page">The page segments.</param>
/// <param name="Globals">The optional page-zero sections.</param>
/// <param name="Size">The expected page dimensions.</param>
/// <param name="Pixels">The packed PDF samples.</param>
internal readonly record struct Jbig2DictionaryContextFixture(byte[] Page, byte[] Globals, ImageSize Size, byte[] Pixels);
