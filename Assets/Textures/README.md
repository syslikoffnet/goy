# BattlegroundX textures

All surface textures are **generated procedurally** at build/edit time by
`Assets/Editor/TextureGenerator.cs` (deterministic seeds, seamless tiling,
written to `Assets/Textures/generated/*.png` and imported automatically).

- CI: `BattlegroundXSceneGenerator.Generate()` calls
  `TextureGenerator.EnsureGenerated()` before the scene is built.
- Editor: menu **BattlegroundX → Generate Textures**.

No third-party texture assets are used; everything here is original,
license-free content.
