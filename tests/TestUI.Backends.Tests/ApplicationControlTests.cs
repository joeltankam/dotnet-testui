using System.ComponentModel;

using TestUI.Backends.Processes;

namespace TestUI.Backends.Tests;

[TestFixture(TestOf = typeof(ApplicationControl))]
internal sealed class ApplicationControlTests
{
    [TestCase("Failed to start: An Application Control policy has blocked this file.", true)]
    [TestCase("System.IO.FileLoadException: (0x800711C7)", true)]
    [TestCase("This program is blocked by group policy.", true)]
    [TestCase("error CS1002: ; expected", false)]
    public void IsBlock_ShouldRecognizeTheOutputOfABlock(string output, bool expected)
    {
        Assert.That(ApplicationControl.IsBlock(output), Is.EqualTo(expected));
    }

    [TestCase(4551, true)]
    [TestCase(1260, true)]
    [TestCase(2, false)]
    public void IsBlock_ShouldRecognizeTheErrorOfABlockedStart(int error, bool expected)
    {
        Assert.That(ApplicationControl.IsBlock(new Win32Exception(error)), Is.EqualTo(expected));
    }
}
