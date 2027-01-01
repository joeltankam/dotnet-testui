# Install from source

You need git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

1. Get the code:

   ```sh
   git clone https://github.com/joeltankam/dotnet-testui
   cd dotnet-testui
   ```

2. Create the packages for your system:

   ```sh
   dotnet run eng/pack.cs -- win-x64 --version 1.0.0-local.1
   ```

   Other systems are `win-arm64`, `osx-arm64`, `osx-x64`, `linux-x64` and `linux-arm64`. The Windows packages can only be created on Windows.

3. Install the exact version from the local source only. This avoids picking up a different build from NuGet.org:

   ```sh
   dotnet tool install -g dotnet-testui --version 1.0.0-local.1 --source artifacts/package/release
   dotnet testui --version
   ```

## Update

Give each build a higher version, so that NuGet does not use an older copy:

```sh
git pull
dotnet run eng/pack.cs -- win-x64 --version 1.0.0-local.2
dotnet tool update -g dotnet-testui --version 1.0.0-local.2 --source artifacts/package/release
```

To try a change without installing anything, see [CONTRIBUTING.md](../../CONTRIBUTING.md#try-your-change).
