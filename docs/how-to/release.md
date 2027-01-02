# Publish a release

For maintainers. A manual run of [Release](../../.github/workflows/release.yml) only tests the packages. **Pushing a version tag starts a real publication** to NuGet.org and GitHub. The tag supplies the release version; normal builds have a `-pre` suffix.

## Set up GitHub once

1. In [Settings > Environments](https://github.com/joeltankam/dotnet-testui/settings/environments), open or create `release`. Under **Deployment branches and tags**, choose **Selected branches and tags**. Add one **tag** rule, `v*`, and no branch rules.
2. Add a **required reviewer** to approve publication after testing. For a solo maintainer, leave **Prevent self-review** off. For a team, require a different reviewer. Consider disabling administrator bypass.
3. Add the **environment secret** `NUGET_USER`. Use the NuGet.org **profile name of the person who creates the policy**, not an email, GitHub login or organization name. The CLI can prompt for it:

   ```sh
   gh secret set NUGET_USER --env release --repo joeltankam/dotnet-testui
   ```

4. In [Settings > Actions](https://github.com/joeltankam/dotnet-testui/settings/actions), allow GitHub-hosted runners and the actions used by the workflow, including `NuGet/login` and `actions/attest`. Leave the default token read-only. The publish job requests `id-token: write` and `attestations: write`; only the GitHub release job requests `contents: write`. No personal access token or stored NuGet API key is needed.
5. Recommended: add a [tag ruleset](https://github.com/joeltankam/dotnet-testui/settings/rules) for `v*` to restrict creation, updates and deletion. Allow only release maintainers to bypass it. An environment rule limits deployments, not who can push a tag.

## Set up NuGet.org once

Sign in with a confirmed account, enable two-factor authentication and open [Trusted Publishing](https://www.nuget.org/account/trustedpublishing). Add a **GitHub Actions** policy:

| Field | Value |
| --- | --- |
| Policy name | For example, `TestUI releases` |
| Package owner | The individual or organization that should own **all seven** packages |
| Repository owner | `joeltankam` |
| Repository | `dotnet-testui` |
| Workflow file | `release.yml` (filename only, not the workflow title or path) |
| Environment | `release` |
| Scope | Push new packages **and** new versions. Do not grant unlisting |
| Package glob | `dotnet-testui*` |

The glob covers `dotnet-testui` and the six IDs below. It also matches other IDs starting with that prefix. Once the first release is indexed, narrow the scope to new versions of the seven existing packages.

| Windows | macOS | Linux |
| --- | --- | --- |
| `dotnet-testui.win-x64` | `dotnet-testui.osx-x64` | `dotnet-testui.linux-x64` |
| `dotnet-testui.win-arm64` | `dotnet-testui.osx-arm64` | `dotnet-testui.linux-arm64` |

Confirm that the policy is active. If it is temporarily active, [check the activation window](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing#policies-pending-full-activation). A policy does **not** reserve a package name. Before the first tag, check that no ID belongs to another publisher. Do not upload a placeholder.

## Rehearse without publishing

From the repository root on Windows, run the pack script. Unlike a single `dotnet pack`, it builds every desktop application and checks the archives and the runtime map:

```sh
dotnet run eng/pack.cs -- --version 1.0.0
```

Run the [Release workflow](https://github.com/joeltankam/dotnet-testui/actions/workflows/release.yml) manually on `master`:

```sh
gh workflow run release.yml --ref master -f version=1.0.0
```

Check the commit SHA and wait for **CI** and **Release** to pass. Inspect the `packages` artifact and the screenshots. The two smoke jobs install from that artifact on Windows and Linux, launch twice and check window reuse. The macOS smoke job is skipped, because its runner stops responding after the window opens. CI still runs the same check on macOS. They exercise the runner architectures, not all six combinations. The publish and GitHub release jobs must be skipped. This does **not** test NuGet credentials.

## Publish only after setup and approval

> [!WARNING]
> A version on NuGet.org is permanent. It can be unlisted but never replaced. Do not tag until the owner has confirmed the policy, the environment secret and the release scope.

Use the full SHA that passed the rehearsal, not the current branch tip. For example, after replacing `VERIFIED_SHA`:

```sh
git tag -a v1.0.0 VERIFIED_SHA -m "TestUI 1.0.0"
git push origin refs/tags/v1.0.0
```

The tag run builds fresh packages. Review the tag SHA, test results and **that run's** artifacts before approving `release` in Actions. The job attests those files, exchanges GitHub OIDC for a short-lived key through `NuGet/login`, uploads the six runtime packages and then the main one. GitHub creates the release with installation instructions, generated notes and the same seven files. A tag like `v1.0.0-rc.1` is also a real publication, marked as a prerelease.

## Check the release

After indexing, check the [NuGet listing](https://www.nuget.org/packages/dotnet-testui), the owner and version of every runtime package, and the [GitHub release](https://github.com/joeltankam/dotnet-testui/releases). On a clean machine:

```sh
dotnet tool install -g dotnet-testui --version 1.0.0 --source https://api.nuget.org/v3/index.json
dotnet testui --version
dotnet testui --help
```

Confirm that the reported version starts with `1.0.0` and run the [tutorial](../tutorials/get-started.md). To verify a file downloaded from **GitHub**, use:

```sh
gh attestation verify dotnet-testui.1.0.0.nupkg --repo joeltankam/dotnet-testui
```

NuGet.org adds its own signature, so those copies differ. Neither signature is Windows application signing.

## If something fails

| Problem | Solution |
| --- | --- |
| *No matching trust policy* | Compare the policy with the table above. The workflow file is a name, without folder |
| The login fails | `NUGET_USER` must be the user who created the policy |
| Publishing stopped in the middle | Confirm the accepted IDs and versions are yours and came from this run. Re-run only the failed jobs with the original artifacts. Existing versions are skipped, not replaced |
| Only the GitHub release failed | Check for an existing draft, then complete it or retry the release job. Do not republish or move the tag |
