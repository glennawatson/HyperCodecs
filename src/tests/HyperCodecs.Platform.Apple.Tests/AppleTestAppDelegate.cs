// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if IOS || TVOS || MACCATALYST
using Foundation;
using UIKit;

namespace HyperCodecs.Tests;

/// <summary>Runs the TUnit tests once the UIKit app has launched; <see cref="AppleTestRunner"/> exits with the result.</summary>
[Register(nameof(AppleTestAppDelegate))]
internal sealed class AppleTestAppDelegate : UIApplicationDelegate
{
    /// <inheritdoc/>
    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        // UIKit waits for this method, so the tests run on the thread pool and exit the process when they finish.
        _ = Task.Run(AppleTestRunner.RunAsync);
        return true;
    }
}
#endif
