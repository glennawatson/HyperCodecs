// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>Waits for queued video decode jobs and reclaims the jobs no frame still holds.</summary>
internal static class PictureJobRetirement
{
    /// <summary>Drains the queue without reporting decode failures, which are reported when each frame is taken.</summary>
    /// <typeparam name="TJob">The decoder's picture-job type.</typeparam>
    /// <param name="queues">The decoder-owned work and reuse queues.</param>
    internal static void Drain<TJob>(in PictureJobQueues<TJob> queues)
        where TJob : DecodeJob
    {
        while (queues.InFlight.TryDequeue(out var job))
        {
            Retire(job, queues.Idle);
        }
    }

    /// <summary>Waits for a dequeued job and returns it for reuse if its frame has also released it.</summary>
    /// <typeparam name="TJob">The decoder's picture-job type.</typeparam>
    /// <param name="job">The job removed from the queue.</param>
    /// <param name="idle">Receives jobs that can be reused.</param>
    internal static void Retire<TJob>(TJob job, Stack<TJob> idle)
        where TJob : DecodeJob
    {
        job.WaitQuietly();
        if (job.Unqueue())
        {
            idle.Push(job);
        }
    }
}
