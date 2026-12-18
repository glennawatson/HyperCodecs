// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Stores a tag's fixed value and the lower bound known by the decoder.</summary>
/// <param name="Value">The smallest tag under this node.</param>
/// <param name="State">The transmitted lower bound and exact-value flag.</param>
internal readonly record struct Jpeg2000EncodeTagTreeNode(int Value, int State);
