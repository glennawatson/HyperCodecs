// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One stream a test program stream map lists.</summary>
/// <param name="StreamType">The stream type.</param>
/// <param name="StreamIdentifier">The stream identifier.</param>
internal sealed record MpegProgramTestStream(int StreamType, byte StreamIdentifier);
