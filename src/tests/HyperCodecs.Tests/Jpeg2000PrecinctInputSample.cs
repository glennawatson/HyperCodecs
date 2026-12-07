// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>The generated codestream and its layout.</summary>
/// <param name="Data">The encoded image.</param>
/// <param name="Size">The full output dimensions.</param>
/// <param name="Prefix">The start of the populated precinct in image coordinates.</param>
/// <param name="Coding">The first payload byte of COD.</param>
/// <param name="FirstPacket">The start of the first precinct packet.</param>
internal readonly record struct Jpeg2000PrecinctInputSample(byte[] Data, ImageSize Size, ImageSize Prefix, int Coding, int FirstPacket);
