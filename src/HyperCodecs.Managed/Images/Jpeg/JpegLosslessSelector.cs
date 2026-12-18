// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Associates one scan component with its difference table.</summary>
/// <param name="Component">The frame component index.</param>
/// <param name="Table">The average Huffman table identifier.</param>
internal readonly record struct JpegLosslessSelector(int Component, int Table);
