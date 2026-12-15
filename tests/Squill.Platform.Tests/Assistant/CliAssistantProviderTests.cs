using System.Text.Json;
using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Platform.Processes;
using Squill.Platform.Settings;
using Xunit;

namespace Squill.Platform.Tests.Assistant;

public sealed class CliAssistantProviderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "squill-tests-" + Guid.NewGuid().ToString("N"));
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private static readonly System.Buffers.SearchValues<char> BatchUnsafe = System.Buffers.SearchValues.Create("\"%!^&|<>()`\r\n");
    private static readonly AssistantRequest Req = new("be brief", [new("user", "first"), new("assistant", "answer"), new("user", "last")]);

    public CliAssistantProviderTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private sealed class FakeRunner(Func<BoundedProcessRequest, BoundedProcessResult> reply) : IBoundedProcessRunner
    {
        public List<BoundedProcessRequest> Calls { get; } = [];

        public bool WorkDirExistedDuringCall { get; private set; }

        public Task<BoundedProcessResult> RunAsync(BoundedProcessRequest request, CancellationToken ct)
        {
            Calls.Add(request);
            WorkDirExistedDuringCall = Directory.Exists(request.WorkingDirectory) && Directory.GetFileSystemEntries(request.WorkingDirectory).Length == 0;
            return Task.FromResult(reply(request));
        }
    }

    private static BoundedProcessResult Ok(string text = "ok") => new(0, text, "", false);

    private AssistantSettings Settings(string args = "--model {model}", string model = "m-1", bool enabled = true) =>
        new(enabled, AssistantProviderKind.Cli, Model: model, CliCommand: Path.Combine(_dir, "fake.exe"), CliArguments: args);

    private static async Task<AssistantErrorKind> KindAsync(Task<AssistantReply> call) =>
        (await Assert.ThrowsAsync<AssistantException>(() => call)).Kind;

    [Fact]
    public async Task Complete_ReplacesModel_SendsPromptOnStdinOnly_AndUsesAFreshEmptyFolder()
    {
        var runner = new FakeRunner(_ => Ok("  reply \n"));
        var reply = await new CliAssistantProvider(Settings(), runner).CompleteAsync(Req, _ct);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("reply", reply.Text);
        Assert.Equal(["--model", "m-1"], call.Arguments);
        Assert.Equal(AssistantCliPrompt.Format(Req), call.StandardInput);
        Assert.DoesNotContain(call.Arguments, a => a.Contains("last", StringComparison.Ordinal) || a.Contains("be brief", StringComparison.Ordinal));
        Assert.True(runner.WorkDirExistedDuringCall);
        Assert.Contains("squill-assistant", call.WorkingDirectory, StringComparison.Ordinal);
        Assert.False(Directory.Exists(call.WorkingDirectory));
        Assert.Equal(TimeSpan.FromSeconds(120), call.Timeout);
    }

    [Fact]
    public void Format_WithoutHistory_EqualsTheHttpPreviewText_AndWithHistoryAddsRoleLines()
    {
        var input = new AssistantContextInput("explain", "PostgreSQL", "16", "select 1", [], new SchemaSnapshot(null, []), ConnectionEnvironment.None, false);
        var plain = AssistantContextBuilder.Build(input, new AssistantSettings(Enabled: true, Model: "m"));
        var cli = AssistantContextBuilder.Build(input, Settings());
        Assert.Equal(plain.Text, cli.Text);
        Assert.Equal("be brief\n\nUser:\nfirst\n\nAssistant:\nanswer\n\nlast", AssistantCliPrompt.Format(Req));
        Assert.Null(plain.CommandLine);
        Assert.Contains("--model m-1", cli.CommandLine, StringComparison.Ordinal);
        Assert.StartsWith(Path.Combine(_dir, "fake.exe"), cli.CommandLine, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--model {model}", "bad model")]
    [InlineData("--x {other}", "m-1")]
    public async Task Complete_BadModelOrPlaceholder_IsRefusedBeforeAnyStart(string args, string model)
    {
        var runner = new FakeRunner(_ => Ok());
        Assert.Equal(AssistantErrorKind.NotConfigured, await KindAsync(new CliAssistantProvider(Settings(args, model), runner).CompleteAsync(Req, _ct)));
        Assert.Empty(runner.Calls);
    }

    [Theory]
    [InlineData(false, "m")]
    [InlineData(true, "")]
    public async Task Complete_DisabledOrEmptyModel_StartsNothing(bool enabled, string model)
    {
        var runner = new FakeRunner(_ => Ok());
        var kind = await KindAsync(new CliAssistantProvider(Settings(model: model, enabled: enabled), runner).CompleteAsync(Req, _ct));
        Assert.Equal(enabled ? AssistantErrorKind.NotConfigured : AssistantErrorKind.Disabled, kind);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task Complete_NonZeroExit_ReportsCodeAndStderrStartNeverStdout()
    {
        var runner = new FakeRunner(_ => new(1, "SECRET-OUT", new string('e', 900), false));
        var ex = await Assert.ThrowsAsync<AssistantException>(() => new CliAssistantProvider(Settings(), runner).CompleteAsync(Req, _ct));
        Assert.Equal(AssistantErrorKind.CommandFailed, ex.Kind);
        Assert.StartsWith("The command exited with code 1.\neee", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-OUT", ex.Message, StringComparison.Ordinal);
        Assert.Equal("The command exited with code 1.\n".Length + 500, ex.Message.Length);
    }

    [Theory]
    [InlineData(BoundedProcessFailure.StartFailed, AssistantErrorKind.CommandNotFound)]
    [InlineData(BoundedProcessFailure.TimedOut, AssistantErrorKind.Timeout)]
    [InlineData(BoundedProcessFailure.UnsafeArgument, AssistantErrorKind.NotConfigured)]
    public async Task Complete_RunnerFailure_IsMapped_AndTheFolderIsGone(BoundedProcessFailure failure, AssistantErrorKind expected)
    {
        var runner = new FakeRunner(_ => throw new BoundedProcessException(failure));
        Assert.Equal(expected, await KindAsync(new CliAssistantProvider(Settings(), runner).CompleteAsync(Req, _ct)));
        Assert.False(Directory.Exists(runner.Calls[0].WorkingDirectory));
    }

    [Fact]
    public async Task Complete_RelativeCommandNotOnPath_IsCommandNotFound()
    {
        var s = Settings() with { CliCommand = "squill-no-such-cli-" + Guid.NewGuid().ToString("N") };
        var runner = new FakeRunner(_ => Ok());
        Assert.Equal(AssistantErrorKind.CommandNotFound, await KindAsync(new CliAssistantProvider(s, runner).CompleteAsync(Req, _ct)));
        Assert.Empty(runner.Calls);
    }

    [Theory]
    [InlineData("  \n")]
    public async Task Complete_EmptyOrTruncatedOutput_IsBadResponse(string text)
    {
        Assert.Equal(AssistantErrorKind.BadResponse, await KindAsync(new CliAssistantProvider(Settings(), new FakeRunner(_ => Ok(text))).CompleteAsync(Req, _ct)));
        Assert.Equal(AssistantErrorKind.BadResponse, await KindAsync(new CliAssistantProvider(Settings(), new FakeRunner(_ => new(0, "x", "", true))).CompleteAsync(Req, _ct)));
    }

    [Fact]
    public async Task Complete_RealFakeCli_EchoesStdinExactly()
    {
        var script = Path.Combine(_dir, "echo.ps1");
        var shScript = Path.Combine(_dir, "echo.sh");
        string program;
        string args;
        if (OperatingSystem.IsWindows())
        {
            await File.WriteAllTextAsync(script, "param($m); [Console]::Out.Write('model=' + $m + \"`n\"); [Console]::Out.Write([Console]::In.ReadToEnd())", _ct);
            program = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            args = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" {{model}}";
        }
        else
        {
            await File.WriteAllTextAsync(shScript, "printf 'model=%s\\n' \"$1\"; cat", _ct);
            program = "/bin/sh";
            args = $"\"{shScript}\" {{model}}";
        }

        var s = Settings(args) with { CliCommand = program, CliTimeoutSeconds = 60 };
        var reply = await new CliAssistantProvider(s, new BoundedProcessRunner()).CompleteAsync(Req, _ct);
        Assert.Equal("model=m-1\n" + AssistantCliPrompt.Format(Req), reply.Text.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void Settings_OldJsonLoadsDefaults_CliRoundTripsByName_AndClampForcesTimeout()
    {
        var old = JsonSerializer.Deserialize("""[{"assistant":{"enabled":true,"provider":"Anthropic","model":"m"}}]""", SettingsJsonContext.Default.ListAppSettings)!;
        Assert.Equal(120, old[0].Assistant!.CliTimeoutSeconds);
        var json = JsonSerializer.Serialize([AppSettings.Default with { Assistant = Settings() }], SettingsJsonContext.Default.ListAppSettings);
        Assert.Contains("\"provider\": \"Cli\"", json, StringComparison.Ordinal);
        Assert.Equal(AssistantProviderKind.Cli, JsonSerializer.Deserialize(json, SettingsJsonContext.Default.ListAppSettings)![0].Assistant!.Provider);
        Assert.Equal(10, (new AssistantSettings(CliTimeoutSeconds: 5)).Clamp().CliTimeoutSeconds);
        Assert.Equal(600, (new AssistantSettings(CliTimeoutSeconds: 9999)).Clamp().CliTimeoutSeconds);
    }

    [Fact]
    public void Presets_ArgumentsSplit_HaveAtMostOneModel_AndPassTheBatchGuard()
    {
        foreach (var preset in AssistantCliPresets.All)
        {
            var parts = BoundedProcessRunner.SplitArguments(preset.Arguments);
            Assert.True(parts.Count(p => p.Contains("{model}", StringComparison.Ordinal)) <= 1, preset.Name);
            Assert.All(parts, p => Assert.True(p.AsSpan().IndexOfAny(BatchUnsafe) < 0, preset.Name));
            Assert.DoesNotContain(parts, p => p.Contains("{prompt}", StringComparison.Ordinal));
        }

        Assert.Equal("claude", AssistantCliPresets.All[0].Program);
        Assert.True(AssistantCliPresets.All[0].DisablesTools);
    }
}
