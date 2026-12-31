# Samples

Small test projects, one per framework. They all contain the same tests: one that passes, one that fails, one that is skipped and one that takes about a second.

The integration tests build and run them, so change both together. `VSTestSample` is not in `Samples.slnx`, because one `dotnet test` command cannot mix VSTest and Microsoft.Testing.Platform.