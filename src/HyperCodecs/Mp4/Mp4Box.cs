// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.Mp4;

/// <summary>One box of an ISO base media file: its type and where its content lies.</summary>
/// <param name="Type">The four character type, as a number.</param>
/// <param name="Start">The index of the first byte of the content.</param>
/// <param name="End">The index after the last byte of the content.</param>
internal readonly record struct Mp4Box(uint Type, int Start, int End);
