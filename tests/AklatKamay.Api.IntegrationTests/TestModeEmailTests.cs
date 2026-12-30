using AklatKamay.Api.Infrastructure;
using AklatKamay.Api.Services;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.IntegrationTests;

public sealed class TestModeEmailTests
{
    private sealed class Machine(string name, string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task Codes_are_written_to_a_file_only_in_development(string environment, bool expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "aklatkamay-tests", Guid.NewGuid().ToString("N"));
        var email = new SmtpAccountEmail(Options.Create(new EmailOptions { TestMode = true }),
            new Machine(environment, root), NullLogger<SmtpAccountEmail>.Instance);

        await email.SendConfirmationAsync("ana@test.local", "123456", CancellationToken.None);

        var file = Path.Combine(root, "App_Data", "codes.txt");
        Assert.Equal(expected, email.IsConfigured);
        Assert.Equal(expected, File.Exists(file) && File.ReadAllText(file).Contains("123456"));
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
