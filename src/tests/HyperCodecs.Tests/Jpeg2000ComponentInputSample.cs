// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The synthetic RGB codestream and the separately encoded reference components.</summary>
/// <param name="Data">The RGB codestream.</param>
/// <param name="Red">The red component encoded as grayscale.</param>
/// <param name="Green">The green component encoded as grayscale.</param>
/// <param name="Blue">The blue component encoded as grayscale.</param>
/// <param name="Markers">The first markers in each header scope.</param>
internal readonly record struct Jpeg2000ComponentInputSample(byte[] Data, byte[] Red, byte[] Green, byte[] Blue, Jpeg2000ComponentInputMarkerPositions Markers);
