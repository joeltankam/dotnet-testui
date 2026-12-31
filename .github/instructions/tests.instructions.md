---
description: NUnit and Moq conventions for test projects
applyTo: "tests/**/*.cs"
---

# Tests

NUnit on Microsoft.Testing.Platform with Moq. `tests/Directory.Build.props` already references the test packages, so test `.csproj` files do not repeat them.

## Structure

- One `internal sealed` fixture per class, `<Class>Tests`, with `[TestFixture(TestOf = typeof(<Class>))]`.
- Name tests `Method_ShouldResult_WhenCondition`.
- Separate arrange, act and assert with blank lines, without `// Arrange` comments.
- Use `[TestCase]` or `[TestCaseSource]` instead of copies of a test that differ only in data.

## Assertions

- Use the constraint model: `Assert.That(actual, Is.EqualTo(expected))`. Do not add FluentAssertions (commercial license since v8).
- In NUnit 5, `Assert.ThrowsAsync` returns a task: `await` it, or nothing is asserted.

## Mocks

- Create `new Mock<T>(MockBehavior.Strict)` inside the test, suffix the variable with `Mock`, and end with `VerifyAll()`.
- Match arguments with values or `It.Is<T>(...)`; use `It.IsAny<T>()` only when the value is irrelevant.
- Use `NullLogger<T>.Instance` instead of mocking loggers.
- Mock dependencies at boundaries, never the type under test or plain data objects.

## Integration tests

- Mark them `[Category("Integration")]`.
- For HTTP, use `WebApplicationFactory<Program>` and replace external dependencies with `ConfigureTestServices`.
