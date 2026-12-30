using NUnit.Framework;

namespace TgHomeBot.Printing.Bambu.Tests;

public class BambuSafetyTests
{
    [TestCase("M112")]
    [TestCase("m502")]
    [TestCase("M999 now")]
    [TestCase("M104 S301")]
    [TestCase("M140 S121")]
    public void ValidateGcode_BlocksDangerousCommands(string gcode)
    {
        Assert.That(BambuSafety.ValidateGcode(gcode), Is.Not.Null);
    }

    [TestCase("G28")]
    [TestCase("M104 S200")]
    [TestCase("M140 S120")]
    public void ValidateGcode_AllowsSafeCommands(string gcode)
    {
        Assert.That(BambuSafety.ValidateGcode(gcode), Is.Null);
    }

    [TestCase("../model.3mf")]
    [TestCase("/etc/model.3mf")]
    public void ValidateRemotePath_RejectsTraversal(string path)
    {
        Assert.That(BambuSafety.ValidateRemotePath(path), Is.Not.Null);
    }

    [Test]
    public void ValidateLocalFile_RejectsUnknownExtension()
    {
        Assert.That(BambuSafety.ValidateLocalFile("model.exe"), Does.Contain("not allowed"));
    }
}
