using CloudyWing.SchemaExporter.Core.Exporting;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

[TestFixture]
public sealed class SchemaFlagsTests {
    [TestCase("YES")]
    [TestCase("Yes")]
    [TestCase("yes")]
    [TestCase("TRUE")]
    [TestCase("true")]
    [TestCase("1")]
    public void IsTrue_WhenValueIsTruthy_ReturnsTrue(string value) {
        Assert.That(SchemaFlags.IsTrue(value), Is.True);
    }

    [TestCase("NO")]
    [TestCase("false")]
    [TestCase("0")]
    [TestCase("")]
    [TestCase(" YES ")]
    [TestCase(null)]
    public void IsTrue_WhenValueIsNotTruthy_ReturnsFalse(string? value) {
        Assert.That(SchemaFlags.IsTrue(value), Is.False);
    }
}
