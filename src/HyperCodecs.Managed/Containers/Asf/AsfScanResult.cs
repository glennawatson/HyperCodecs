// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>The media objects found in the data packets of an ASF file.</summary>
/// <param name="Objects">The complete objects in file order, in an array rented from the shared pool that the container returns.</param>
/// <param name="ObjectCount">The objects in use at the start of <paramref name="Objects"/>.</param>
/// <param name="Fragments">The fragments the objects are made of, in an array rented from the shared pool that the container returns.</param>
/// <param name="End">The time in seconds at which the last object ends.</param>
internal readonly record struct AsfScanResult(AsfObject[] Objects, int ObjectCount, AsfFragment[] Fragments, double End);
