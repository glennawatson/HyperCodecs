// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One entry of a JPEG XR image directory.</summary>
/// <param name="Tag">The tag identifier.</param>
/// <param name="Type">The element type.</param>
/// <param name="Count">The element count.</param>
/// <param name="Value">The inline value or the byte offset.</param>
internal readonly record struct JpegXrDirectoryEntry(ushort Tag, ushort Type, uint Count, uint Value);
