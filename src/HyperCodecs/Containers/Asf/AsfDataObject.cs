// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>What an ASF file's data object says about where the packets lie.</summary>
/// <param name="Range">Where the packets lie.</param>
/// <param name="IsComplete">Whether the whole data object lies in the file, so the objects after it can be read.</param>
internal readonly record struct AsfDataObject(AsfDataRange Range, bool IsComplete);
