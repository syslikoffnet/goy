using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// CI helper: scene assets are not committed to the repository, so in batch
/// mode (headless CI builds) the main scene is generated on demand before
/// any build runs.
/// </summary>
public static class CIAutoSetup
{
    private const string MainScenePath = "Assets/Scenes/BattlegroundX_Main.unity";

    [InitializeOnLoadMethod]
    private static void EnsureBuildScenesInBatchMode()
    {
        if (!Application.isBatchMode)
            return;

        if (!File.Exists(MainScenePath))
        {
            Debug.Log("[CI] Main scene not found — generating with BattlegroundXSceneGenerator.Generate()");
            BattlegroundXSceneGenerator.Generate();
        }

        // Keep build settings in sync: only the generated main scene is
        // needed (no code loads a separate Lobby scene).
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MainScenePath, true)
        };
    }
}
