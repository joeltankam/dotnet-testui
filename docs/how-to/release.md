# Publish a release

For maintainers. Pushing a version tag publishes the tool to NuGet.org and creates a GitHub release. No API key is stored anywhere: NuGet.org trusts the [release workflow](../../.github/workflows/release.yml) through [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing).

## Once: set up publishing

1. **On NuGet.org**, open [Trusted Publishing](https://www.nuget.org/account/trustedpublishing) and add a policy:

   | Field | Value |
   | --- | --- |
   | Repository owner | `joeltankam` |
   | Repository | `dotnet-testui` |
   | Workflow file | `release.yml` |
   | Environment | `release` |

   Its scope must allow new packages, because the first release creates seven of them.

2. **On GitHub**, create the environment that the policy names, and save your NuGet.org user name in it. It is the name of your profile, not your email address:

   ```sh
   gh api --method PUT repos/joeltankam/dotnet-testui/environments/release
   gh secret set NUGET_USER --env release --repo joeltankam/dotnet-testui
   ```

3. Recommended: in **Settings > Environments > release**, add yourself as a required reviewer, and allow only tags that match `v*`. Each release then waits for your approval.

## Every time: publish a version

1. Try the packages. This publishes nothing:

   ```sh
   gh workflow run release.yml
   ```

2. In [CHANGELOG.md](../../CHANGELOG.md), rename `[Unreleased]` to the version and its date, such as `## [0.1.0] - 2027-01-15`. Add a new empty `[Unreleased]` section above it, and update the links at the end.

3. Commit, wait until CI passes, then push the tag:

   ```sh
   git tag v0.1.0
   git push origin v0.1.0
   ```

A version with a suffix, such as `v0.1.0-beta.1`, is a prerelease: people only get it with `--prerelease`.

> [!WARNING]
> A version on NuGet.org is permanent. It can be hidden, but neither replaced nor used again.

## What the workflow does

1. **Pack**, on Windows: reads the version from the tag, runs the tests, and creates one package per system and the main package.
2. **Try**, on Windows, macOS and Linux: installs those packages, starts the tool twice and saves a picture of the screen.
3. **Publish**: attests where the packages were built, then uploads them unchanged. The main package comes last, because it refers to the others.
4. **GitHub release**: attaches the packages and copies the section of the changelog.

NuGet.org needs a few minutes before a new version can be installed.

## If something fails

| Problem | Solution |
| --- | --- |
| *No matching trust policy* | Compare the policy with the table above. The workflow file is a name, without folder |
| The login fails | `NUGET_USER` must be the user who created the policy |
| Publishing stopped in the middle | Run the failed job again. Packages that are already there are skipped |
| *CHANGELOG.md has no section* | Add it, delete the tag, and push the tag again. Nothing was published yet |

## Check a downloaded package

Packages of a GitHub release can be verified. NuGet.org adds its own signature, so its copies differ:

```sh
gh attestation verify dotnet-testui.0.1.0.nupkg --repo joeltankam/dotnet-testui
```
