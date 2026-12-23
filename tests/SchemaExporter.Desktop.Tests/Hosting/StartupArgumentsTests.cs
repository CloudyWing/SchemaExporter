using CloudyWing.SchemaExporter.Desktop.Hosting;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Hosting;

[TestFixture]
public sealed class StartupArgumentsTests {
    [Test]
    public void AreSupported_NoArguments_ReturnsTrue() {
        Assert.That(StartupArguments.AreSupported([]), Is.True);
    }

    [Test]
    public void AreSupported_ThreeAllowedArguments_ReturnsTrue() {
        string[] arguments = ["--desktopkit-restart-after=123", "--desktopkit-restart-trigger=Exception", "--start-minimized"];

        Assert.That(StartupArguments.AreSupported(arguments), Is.True);
    }

    [TestCase("export")]
    [TestCase("--start-minimized=1")]
    [TestCase("--Start-Minimized")]
    [TestCase("--DesktopKit-Restart-After=123")]
    public void AreSupported_AllowedMixedWithUnsupported_ReturnsFalse(string unsupported) {
        Assert.That(StartupArguments.AreSupported(["--start-minimized", unsupported]), Is.False);
    }
}
