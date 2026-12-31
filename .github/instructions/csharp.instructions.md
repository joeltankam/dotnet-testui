---
description: C# conventions that .editorconfig and analyzers do not enforce
applyTo: "**/*.cs"
---

# C\#

Formatting, naming and style come from `.editorconfig` and fail the build. These rules cover what the tools cannot check.

- Check for null with `is null` and `is not null`, which cannot be overloaded.
- Trust nullable annotations. Validate at public and HTTP boundaries (`ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrWhiteSpace`), not again inside.
- Make new types `internal` and `sealed` unless something needs them public or derived.
- Give public APIs XML docs that state behavior and exceptions. Skip comments that restate the code.
- Prefer block bodies for methods.
- Stay async: no `.Result`, `.Wait()` or `async void` (except event handlers). Accept a `CancellationToken` and pass it on.
- Use `ConfigureAwait(false)` in library projects. ASP.NET Core code does not need it.
- Inject `TimeProvider` instead of reading `DateTime.Now`, and use `IHttpClientFactory` or typed clients instead of `new HttpClient()`.
- Log with `[LoggerMessage]` source-generated methods and structured placeholders, not interpolated strings.
- Catch only exceptions you can handle, and rethrow with `throw;`.

## ASP.NET Core

- Keep `Program.cs` to composition and put endpoints in `Map...` extension methods.
- Return `TypedResults` with `Results<...>` so OpenAPI metadata is inferred.
- Report errors as `ProblemDetails` without exposing exception details to clients.
