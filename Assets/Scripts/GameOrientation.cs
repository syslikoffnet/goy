using UnityEngine;

/// <summary>
/// Forces landscape orientation at startup regardless of PlayerSettings.
/// The game must never run in portrait (phone-feed) mode; it may auto-rotate
/// between the two landscape directions only.
/// </summary>
public static class GameOrientation
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Apply()
    {
        Screen.autorotateToPortrait = false;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = true;
        Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.AutoRotation;
    }
}
