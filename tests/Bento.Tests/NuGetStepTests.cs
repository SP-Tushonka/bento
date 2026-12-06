using Bento.Steps;
using NUnit.Framework;

namespace Bento.Tests;

[TestFixture]
public class NuGetStepTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"bento-tests-{Path.GetRandomFileName()}");
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public void ModulesWithPackageIdArePacked()
    {
        WriteProps("<PackageId>$(MSBuildProjectName)</PackageId>");

        Assert.That(NuGetStep.NamesModulePackages(_root), Is.True);
    }

    [Test]
    public void ModulesWithPackageIdInAProjectArePacked()
    {
        WriteProps("<IsPackable>false</IsPackable>");
        var project = Path.Combine(_root, "SPTushonka.Build");
        Directory.CreateDirectory(project);
        File.WriteAllText(
            Path.Combine(project, "SPTushonka.Build.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><PackageId>SPTushonka.Modules</PackageId></PropertyGroup></Project>"
        );

        Assert.That(NuGetStep.NamesModulePackages(_root), Is.True);
    }

    [Test]
    public void ModulesWithoutPackageIdAreNotPacked()
    {
        WriteProps("<TargetFramework>netstandard2.1</TargetFramework>");

        Assert.That(NuGetStep.NamesModulePackages(_root), Is.False);
    }

    [Test]
    public void ModulesWithoutPropsAreNotPacked()
    {
        Assert.That(NuGetStep.NamesModulePackages(_root), Is.False);
    }

    private void WriteProps(string properties)
    {
        File.WriteAllText(
            Path.Combine(_root, "Directory.Build.props"),
            $"<Project><PropertyGroup>{properties}</PropertyGroup></Project>"
        );
    }
}
