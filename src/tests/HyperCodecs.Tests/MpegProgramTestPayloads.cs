// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;
using HyperCodecs.Containers.MpegProgram;

namespace HyperCodecs.Tests;

/// <summary>A source stream in memory and the payloads in it that a joined stream is made of.</summary>
/// <param name="Source">The source stream.</param>
/// <param name="Segments">Where the payloads lie in the source, in a pooled list the test gives back.</param>
internal sealed record MpegProgramTestPayloads(MemoryStream Source, ContainerPooledList<MpegProgramVideoSegment> Segments);
