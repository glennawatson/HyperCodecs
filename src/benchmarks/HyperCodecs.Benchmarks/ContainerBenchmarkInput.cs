// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Benchmarks;

/// <summary>Holds one benchmark instance's open container and reusable packet.</summary>
/// <param name="Container">The container kept open between iterations.</param>
/// <param name="Packet">The packet used to read the container.</param>
/// <param name="Path">The fixture's full path, when it is backed by a file.</param>
internal sealed record ContainerBenchmarkInput(MediaContainer Container, MediaPacket Packet, string Path);
