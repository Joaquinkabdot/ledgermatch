using System.Diagnostics;

namespace LedgerMatch.IntegrationTests.Infrastructure;

/// <summary>
/// Decides whether the Testcontainers tests can run. On a developer machine without a running Docker daemon they are
/// skipped, so <c>dotnet test</c> still runs every unit test. On CI (<c>CI=true</c>, set by GitHub Actions) they are
/// never skipped: a missing Docker must fail the build instead of hiding the tests.
/// </summary>
public static class DockerEnvironment
{
    private static readonly Lazy<string?> LazySkipReason = new(ComputeSkipReason);

    /// <summary><c>null</c> when the integration tests must run; otherwise why they are skipped.</summary>
    public static string? SkipReason => LazySkipReason.Value;

    private static string? ComputeSkipReason()
    {
        if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return IsDockerReachable()
            ? null
            : "Docker is not available: skipping Testcontainers integration tests (they run in CI).";
    }

    private static bool IsDockerReachable()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("docker", "version --format {{.Server.Version}}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (process is null)
            {
                return false;
            }

            if (!process.WaitForExit(TimeSpan.FromSeconds(15)))
            {
                process.Kill(entireProcessTree: true);
                return false;
            }

            return process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // The docker CLI is not installed.
            return false;
        }
    }
}

/// <summary>A <see cref="FactAttribute"/> that needs Docker; see <see cref="DockerEnvironment"/>.</summary>
public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute() => Skip = DockerEnvironment.SkipReason;
}

/// <summary>A <see cref="TheoryAttribute"/> that needs Docker; see <see cref="DockerEnvironment"/>.</summary>
public sealed class IntegrationTheoryAttribute : TheoryAttribute
{
    public IntegrationTheoryAttribute() => Skip = DockerEnvironment.SkipReason;
}
