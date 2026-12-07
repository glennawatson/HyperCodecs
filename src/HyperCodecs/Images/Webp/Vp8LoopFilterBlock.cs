// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The mode and coefficient information retained until filtering.</summary>
/// <param name="SubblockMode">Whether the luma subblocks were predicted independently.</param>
/// <param name="FilterInner">Whether the internal subblock edges require filtering.</param>
internal readonly record struct Vp8LoopFilterBlock(bool SubblockMode, bool FilterInner);
