// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A fixture file the VP6 stream builder writes.</summary>
/// <param name="Name">The file name without its extension.</param>
/// <param name="Extension">The file extension, including the dot.</param>
/// <param name="Bytes">The file.</param>
internal sealed record Vp6BuiltFixture(string Name, string Extension, byte[] Bytes);
