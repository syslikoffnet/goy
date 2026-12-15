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
