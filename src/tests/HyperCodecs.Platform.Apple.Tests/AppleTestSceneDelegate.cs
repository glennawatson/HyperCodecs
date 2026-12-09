// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if IOS || TVOS || MACCATALYST
using Foundation;
using UIKit;

namespace HyperCodecs.Tests;

/// <summary>Shows an empty window for the app's one scene, which UIKit requires from SDK 27; the tests run from <see cref="AppleTestAppDelegate"/>.</summary>
[Register(nameof(AppleTestSceneDelegate))]
internal sealed class AppleTestSceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    /// <summary>Gets or sets the scene's window.</summary>
    [Export("window")]
    public UIWindow? Window { get; set; }

    /// <summary>Shows the window when UIKit connects the scene.</summary>
    /// <param name="scene">The scene.</param>
    /// <param name="session">The scene's session.</param>
    /// <param name="connectionOptions">The connection options.</param>
    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene)
        {
            return;
        }

        var window = new UIWindow(windowScene);
        window.RootViewController = new();
        window.MakeKeyAndVisible();
        Window = window;
    }
}
#endif
