// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>The scheduling and reuse queues owned by a single video decoder.</summary>
/// <typeparam name="TJob">The decoder's picture-job type.</typeparam>
/// <param name="InFlight">Jobs submitted to the workers in decode order.</param>
/// <param name="Idle">Jobs no longer held by the decoder or a frame.</param>
internal readonly record struct PictureJobQueues<TJob>(Queue<TJob> InFlight, Stack<TJob> Idle)
    where TJob : DecodeJob;
