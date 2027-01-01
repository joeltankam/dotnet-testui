# Get started

In this tutorial you install TestUI, run the tests of a small project, find out why one fails, and fix it.

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

## 1. Install the tool

Use the stable package from NuGet.org. If there is no [release](https://github.com/joeltankam/dotnet-testui/releases) yet, [install from source](../how-to/install-from-source.md) instead.

```sh
dotnet tool install -g dotnet-testui
dotnet testui --version
```

## 2. Create a test project

```sh
dotnet new nunit -o Shop.Tests
cd Shop.Tests
```

Replace the content of `UnitTest1.cs`:

```csharp
using NUnit.Framework;

namespace Shop.Tests;

public class CartTests
{
    [Test]
    public void Total_ShouldAddThePrices()
    {
        Assert.That(7.00m + 3.50m, Is.EqualTo(10.50m));
    }

    [Test]
    public void Total_ShouldIncludeTaxes()
    {
        var total = 10.50m;

        Assert.That(total, Is.EqualTo(11.55m));
    }
}
```

## 3. Run the tests

```sh
dotnet testui .
```

The window opens, builds the project and runs its tests. They appear in the tree on the left, with their status.

The bar at the top shows the proportions: one test passed and one failed.

## 4. Look at the failure

Press **F8** to go to the failed test. The right side shows:

- the message of the framework;
- the **difference** between the expected and the actual value;
- the **source** of the test, with the line that failed;
- the **stack trace**.

![Details of a failed test](../images/window-light.png)

## 5. Fix it

1. Press **F12**. The test opens in your editor at the line that failed.
2. Change `var total = 10.50m;` to `var total = 10.50m * 1.1m;` and save.
3. Back in TestUI, press **Ctrl+B** to build, then **Ctrl+Shift+F** to run what failed.

The bar is green.

## Next steps

- [Run tests](../how-to/run-tests.md): selections, repetitions and stopping.
- [Search](../reference/search.md): find tests by name, status or category.
- [Settings](../reference/settings.md): choose your editor and theme.
