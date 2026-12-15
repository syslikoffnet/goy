using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// CI helper: the main scene is generated in a separate pre-build step
/// (see unity-ci.yml). This hook only validates that the scene exists and
/// keeps the build settings in sync — generation itself must NOT run here,
/// inside the build session.
/// </summary>
public static class CIAutoSetup
{
    private const string MainScenePath = "Assets/Scenes/BattlegroundX_Main.unity";

    [InitializeOnLoadMethod]
    private static void EnsureBuildScenesInBatchMode()
    {
        if (!Application.isBatchMode)
            return;

        // Force 64-bit Android APK (ARM64 + ARMv7). The ProjectSettings key
        // alone was not picked up by the CI editor, so set it from code before
        // every build session.
        PlayerSettings.Android.targetArchitectures =
            AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
        // ProjectSettings.asset carries legacy m_-prefixed keys that Unity 2022
        // ignores (it reads `scriptingBackend:`), so the backend silently stayed
        // Mono2x — and Mono cannot produce arm64. Force IL2CPP from code.
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android,
            ScriptingImplementation.IL2CPP);
        int inputHandler = -1;
        var getInput = typeof(PlayerSettings).GetMethod("GetActiveInputHandler",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (getInput != null) inputHandler = (int)getInput.Invoke(null, null);
        Debug.Log("[CI] ARCHE=" + PlayerSettings.Android.targetArchitectures +
                  " backend=" + PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) +
                  " input=" + inputHandler);

        // Scene does not exist yet during the generation step — that is the
        // expected state, do not log errors (Unity batchmode exits with code 1
        // when any error was logged, which failed the generation step).
        if (!File.Exists(MainScenePath))
            return;

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MainScenePath, true)
        };
    }
}
