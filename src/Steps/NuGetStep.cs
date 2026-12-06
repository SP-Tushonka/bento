using System.Xml.Linq;

namespace Bento.Steps;

/// <summary>
/// A packed NuGet package.
/// </summary>
public sealed record NuGetPackage(string Id, string Version, string File);

/// <summary>
/// Packs the server libraries into .nupkg files under the output dir. Bento only produces the packages; pushing them to
/// a feed is left to the orchestrating workflow, so no API key ever enters the build.
/// </summary>
public static class NuGetStep
{
    public const string Stage = "nuget";

    /// <summary>
    /// Packs the server solution into NuGetDir, prunes any .nupkg the orchestrating workflow does not publish, then
    /// returns the recorded packages.
    /// </summary>
    public static async Task<IReadOnlyList<NuGetPackage>> RunAsync(
        BuildContext ctx,
        BuildLogger log,
        CancellationToken cancellationToken = default
    )
    {
        var repo = ctx.Server!;
        var version = BuildRules.NuGetVersion(ctx.BuildType, ctx.Version, ctx.BuildTimeUtc);
        var packageIds = ServerLayout.Detect(repo.Path).PackageIds();
        Directory.CreateDirectory(ctx.NuGetDir);

        log.Status(Stage, $"packing {version} ({ctx.BuildConfig})...");
        string[] arguments = ["pack", "-o", ctx.NuGetDir, "-c", ctx.BuildConfig, $"-p:Version={version}"];
        var exitCode = await ProcessRunner.RunAsync(
            "dotnet",
            arguments,
            repo.Path,
            onLine: line => log.Line(Stage, line),
            cancellationToken: cancellationToken
        );
        if (exitCode != 0)
        {
            throw new StageFailedException(Stage, $"NuGet pack failed (exit {exitCode}).");
        }

        var packages = new List<NuGetPackage>();
        foreach (var id in packageIds)
        {
            var file = Path.Combine(ctx.NuGetDir, $"{id}.{version}.nupkg");
            if (File.Exists(file))
            {
                packages.Add(new NuGetPackage(id, version, file));
            }
            else
            {
                log.Line(Stage, $"expected package not produced: {Path.GetFileName(file)}");
            }
        }

        PruneExtras(ctx.NuGetDir, packages, log);

        return packages;
    }

    /// <summary>
    /// Packs the modules built by the modules stage into ModuleNuGetDir and returns them. A checkout that sets no
    /// PackageId gets no packages, as its projects would pack under their assembly names.
    /// </summary>
    public static async Task<IReadOnlyList<NuGetPackage>> PackModulesAsync(
        BuildContext ctx,
        BuildLogger log,
        CancellationToken cancellationToken = default
    )
    {
        var repoPath = ctx.Modules!.Path;
        var projectDir = ctx.Il2Cpp ? repoPath : ModulesStep.ResolveMonoProjectDir(repoPath);
        if (!NamesModulePackages(projectDir))
        {
            log.Line(Stage, "the modules set no PackageId, so no module packages are packed");
            return [];
        }

        var version = BuildRules.NuGetVersion(ctx.BuildType, ctx.Version, ctx.BuildTimeUtc);
        var versionProperty = ctx.Il2Cpp ? "SPTushonkaVersion" : ctx.ModulesVersionProperty;
        Fs.DeleteDirectory(ctx.ModuleNuGetDir);
        Directory.CreateDirectory(ctx.ModuleNuGetDir);

        log.Status(Stage, $"packing modules {version}...");
        // The game references are deleted after the modules build, and packing the existing build output does not need them
        string[] arguments =
        [
            "pack",
            "-c",
            "Release",
            "--no-build",
            "-o",
            ctx.ModuleNuGetDir,
            $"-p:{versionProperty}={ctx.Version}",
            $"-p:PackageVersion={version}",
        ];
        var exitCode = await ProcessRunner.RunAsync(
            "dotnet",
            arguments,
            projectDir,
            onLine: line => log.Line(Stage, line),
            cancellationToken: cancellationToken
        );
        if (exitCode != 0)
        {
            throw new StageFailedException(Stage, $"Module NuGet pack failed (exit {exitCode}).");
        }

        var suffix = $".{version}.nupkg";
        return Directory
            .EnumerateFiles(ctx.ModuleNuGetDir, $"*{suffix}")
            .Select(file => new NuGetPackage(Path.GetFileName(file)[..^suffix.Length], version, file))
            .OrderBy(package => package.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Whether the modules checkout at projectDir sets a PackageId in a project or its Directory.Build.props.
    /// </summary>
    public static bool NamesModulePackages(string projectDir)
    {
        var props = Path.Combine(projectDir, "Directory.Build.props");
        var files = Directory.EnumerateFiles(projectDir, "*.csproj", SearchOption.AllDirectories);
        if (File.Exists(props))
        {
            files = files.Prepend(props);
        }

        return files.Any(file => XDocument.Load(file).Descendants("PackageId").Any());
    }

    // dotnet pack emits a .nupkg per packable project. Remove anything that is not a recorded package so the output
    // directory matches the packages the workflow publishes.
    private static void PruneExtras(string nugetDir, IReadOnlyList<NuGetPackage> packages, BuildLogger log)
    {
        var keep = packages.Select(p => Path.GetFullPath(p.File)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(nugetDir))
        {
            if (keep.Contains(Path.GetFullPath(path)))
            {
                continue;
            }

            File.Delete(path);
            log.Line(Stage, $"pruned {Path.GetFileName(path)}");
        }
    }
}
