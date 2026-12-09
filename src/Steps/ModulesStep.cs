namespace Bento.Steps;

/// <summary>
/// Builds the modules solution and returns its Build directory. The game references come from NuGet packages, so
/// nothing is prepared beforehand.
/// </summary>
public static class ModulesStep
{
    public const string Stage = "modules";

    public static async Task<string> RunAsync(
        BuildContext ctx,
        BuildLogger log,
        CancellationToken cancellationToken = default
    )
    {
        var repoPath = ctx.Modules!.Path;
        if (!File.Exists(Path.Combine(repoPath, "Modules.slnx")))
        {
            throw new StageFailedException(
                Stage,
                $"No modules solution found under {repoPath}.",
                "Expected Modules.slnx at the repo root."
            );
        }

        // Il2cpp builds go through SPTushonka.Build, which aggregates the plugins into Build/
        var versionProperty = ctx.Il2Cpp ? "SPTushonkaVersion" : ctx.ModulesVersionProperty;
        string[] arguments = ctx.Il2Cpp
            ?
            [
                "build",
                Path.Combine("SPTushonka.Build", "SPTushonka.Build.csproj"),
                "-c",
                "Release",
                $"-p:{versionProperty}={ctx.Version}",
            ]
            : ["build", "-c", "Release", $"-p:{versionProperty}={ctx.Version}"];

        log.Status(Stage, $"building modules (Release, {versionProperty}={ctx.Version})...");
        await BuildAsync(arguments, repoPath, log, cancellationToken);

        return BuildDirOf(repoPath);
    }

    private static async Task BuildAsync(
        string[] arguments,
        string workingDir,
        BuildLogger log,
        CancellationToken cancellationToken
    )
    {
        var exitCode = await ProcessRunner.RunAsync(
            "dotnet",
            arguments,
            workingDir,
            onLine: line => log.Line(Stage, line),
            cancellationToken: cancellationToken
        );
        if (exitCode != 0)
        {
            throw new StageFailedException(Stage, $"Modules build failed (exit {exitCode}).");
        }
    }

    private static string BuildDirOf(string projectDir)
    {
        var buildDir = Path.Combine(projectDir, "Build");
        if (!Directory.Exists(buildDir) || !Directory.EnumerateFileSystemEntries(buildDir).Any())
        {
            throw new StageFailedException(Stage, $"Modules build produced nothing at {buildDir}.");
        }

        return buildDir;
    }
}
