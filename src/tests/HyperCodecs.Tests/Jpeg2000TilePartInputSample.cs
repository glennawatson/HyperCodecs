// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>The complete generated sample.</summary>
/// <param name="Data">The interleaved codestream.</param>
/// <param name="Reference">The equivalent single-part codestream.</param>
/// <param name="Size">The output pixel dimensions.</param>
/// <param name="First">The first part's SOT marker.</param>
/// <param name="SecondRound">The SOT marker of the first continuation part.</param>
/// <param name="Last">The final part's SOT marker.</param>
internal readonly record struct Jpeg2000TilePartInputSample(byte[] Data, byte[] Reference, ImageSize Size, int First, int SecondRound, int Last);
