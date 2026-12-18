// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Playback;
using ReactiveUI.Primitives.Signals;

namespace HyperCodecs.Tests.Playback;

/// <summary>Tests that disposing a media player while a picture thread publishes never throws.</summary>
public sealed class MediaPlayerDisposeTests
{
    /// <summary>The players disposed while a thread publishes.</summary>
    private const int Rounds = 200;

    /// <summary>Publishing during disposal completes without an exception.</summary>
    /// <returns>A task that completes when the check ends.</returns>
    [Test]
    public async Task PublishingWhileDisposingDoesNotThrow()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var player = new PublishingPlayer();
            using var started = new ManualResetEventSlim(false);
            Exception? failure = null;
            var publisher = new Thread(() =>
            {
                started.Set();
                try
                {
                    for (var i = 0; i < Rounds; i++)
                    {
                        player.PublishNow();
                    }
                }
                catch (ObjectDisposedException exception)
                {
                    failure = exception;
                }
            });
            publisher.Start();
            started.Wait();
            player.Dispose();
            publisher.Join();

            await Assert.That(failure).IsNull();
        }
    }

    /// <summary>A player whose only job is to publish on demand.</summary>
    private sealed class PublishingPlayer : MediaPlayerBase
    {
        /// <summary>Publishes the current snapshot.</summary>
        public void PublishNow() => Publish();

        /// <inheritdoc />
        public override IObservable<bool> Open(string path) => Signal.Return(false);

        /// <inheritdoc />
        protected override IObservable<string?> PlayFile(string path, TimeSpan start, MediaInfo info, FramePump? pump) =>
            Signal.Return<string?>(null);
    }
}
