# Releases

TestUI releases are published on [NuGet.org](https://www.nuget.org/packages/dotnet-testui) and [GitHub](https://github.com/joeltankam/dotnet-testui/releases).

The [release workflow](../../.github/workflows/release.yml) builds and verifies the packages. A manual run rehearses without publishing; pushing a version tag starts a release. The release smoke checks run on Windows and Linux. The macOS release smoke check is currently skipped; CI runs a macOS smoke check separately.

The packages are published through NuGet trusted publishing. Files downloaded from GitHub can be verified with a build attestation. Neither is a Windows application signature; see [startup troubleshooting](troubleshoot.md) for application control issues.
