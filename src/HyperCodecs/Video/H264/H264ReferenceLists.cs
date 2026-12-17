// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>The two reference lists of a B slice.</summary>
/// <param name="List0">Reference list 0.</param>
/// <param name="List1">Reference list 1.</param>
[DebuggerDisplay("H264ReferenceLists: {List0}, {List1}")]
public readonly record struct H264ReferenceLists(H264ReferencePicture[] List0, H264ReferencePicture[] List1);
