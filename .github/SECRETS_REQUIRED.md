# GitHub Secrets Required for CI

Add these in your GitHub repo → **Settings → Secrets and variables → Actions → New repository secret**.

| Secret Name | Value |
|---|---|
| `UNITY_EMAIL` | The email address of your Unity account |
| `UNITY_PASSWORD` | The password of your Unity account |

That's it — **no `UNITY_LICENSE` / `.ulf` file is required.** Every CI run
acquires a free Unity Personal seat from your credentials
(`game-ci` `personal` activation) and returns it when the job finishes.

## If you signed up with Google / Facebook / Apple

Social-login Unity accounts have no password. Create one:

1. Open https://id.unity.com → **Forgot password?**
2. Enter your account email → open the reset link in your inbox.
3. Set a password. (Also disable two-factor authentication if enabled.)

## Tips

- **Watch your inbox** during the first runs: hosted runners change IP, so
  Unity may send a "new device" confirmation email. Approve it and re-run.
- A dedicated CI-only Unity account is more reliable than a personal one
  (game-ci recommendation).
- Never commit secrets to git. Never commit `.ulf`, `.alf`, keystore files,
  or Unity Cloud credentials.

## The CI workflow

`.github/workflows/unity-ci.yml` uses the [game-ci CLI](https://github.com/game-ci/cli)
(`game-ci build`) — builds Android APK and Windows x64 sequentially (a
Personal account holds a single seat, so builds must not run in parallel).
