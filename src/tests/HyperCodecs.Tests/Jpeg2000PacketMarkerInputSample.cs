// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A generated codestream and the locations of its marker test fields.</summary>
/// <param name="Data">The codestream with packet markers.</param>
/// <param name="Coding">The COD marker flags position.</param>
/// <param name="Start">The first present SOP, or negative one when absent.</param>
/// <param name="EndHeader">The first EPH, or negative one when absent.</param>
internal readonly record struct Jpeg2000PacketMarkerInputSample(byte[] Data, int Coding, int Start, int EndHeader);
