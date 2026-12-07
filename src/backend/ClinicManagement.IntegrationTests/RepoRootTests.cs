namespace ClinicManagement.IntegrationTests;

public sealed class RepoRootTests
{
    [Fact]
    public void Repo_root_is_the_checkout_that_built_these_tests_even_inside_a_worktree()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "src", "backend", "ClinicManagement.sln")))
            directory = directory.Parent;
        Assert.NotNull(directory);

        Assert.Equal(directory.FullName, GateBModelPipelineTests.RepoRoot());
    }
}
