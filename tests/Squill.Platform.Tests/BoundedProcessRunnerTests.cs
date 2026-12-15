using Squill.Platform.Processes;
using Xunit;

namespace Squill.Platform.Tests;

public sealed class BoundedProcessRunnerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "squill-tests-" + Guid.NewGuid().ToString("N"));
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly BoundedProcessRunner _runner = new();

    public BoundedProcessRunnerTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // A cold powershell.exe start can be slow on a loaded runner.
    private BoundedProcessRequest Shell(string windows, string unix, string? input = null, int max = 65536, int seconds = 60, params string[] extra) => OperatingSystem.IsWindows()
        ? new("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", windows, .. extra], input, _dir, TimeSpan.FromSeconds(seconds), max)
        : new("sh", ["-c", unix, "sh", .. extra], input, _dir, TimeSpan.FromSeconds(seconds), max);

    [Fact]
    public void SplitArguments_GroupsQuotesAndKeepsBackslashesLiteral()
    {
        Assert.Equal(["op", "read", "op://v/i;rm -rf x", @"C:\a b\c"], BoundedProcessRunner.SplitArguments(@"op  read ""op://v/i;rm -rf x"" ""C:\a b\c"""));
        Assert.Equal(["a", ""], BoundedProcessRunner.SplitArguments("a \"\""));
        Assert.Empty(BoundedProcessRunner.SplitArguments(""));
    }

    [Fact]
    public async Task RunAsync_StandardInput_ReachesTheProgramAsUtf8WithoutBom()
    {
        var result = await _runner.RunAsync(Shell(
            "$m=New-Object IO.MemoryStream; [Console]::OpenStandardInput().CopyTo($m); [Console]::Out.Write([BitConverter]::ToString($m.ToArray()))",
            "od -An -tx1 -v | tr -d ' \\n' | tr a-f A-F", "a\u00e9"), _ct);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(OperatingSystem.IsWindows() ? "61-C3-A9" : "61C3A9", result.StandardOutput.Trim());
    }

    [Fact]
    public async Task RunAsync_OneMegabyteInAndOut_DoesNotDeadlock()
    {
        var input = new string('x', 1 << 20);
        var result = await _runner.RunAsync(Shell(
            "[Console]::Out.Write([string]::new('a', 1048576)); [Console]::Out.Flush(); [Console]::In.ReadToEnd() | Out-Null",
            "head -c 1048576 /dev/zero | tr '\\0' a; cat >/dev/null", input, max: 2 << 20, seconds: 60), _ct);
        Assert.Equal((0, 1 << 20, false), (result.ExitCode, result.StandardOutput.Length, result.OutputTruncated));
    }

    [Fact]
    public async Task RunAsync_OutputOverTheCap_IsTruncatedToExactlyTheCap()
    {
        var result = await _runner.RunAsync(Shell("[Console]::Out.Write([string]::new('a', 10000))", "head -c 10000 /dev/zero | tr '\\0' a", max: 100), _ct);
        Assert.Equal((100, true), (result.StandardOutput.Length, result.OutputTruncated));
    }

    [Fact]
    public async Task RunAsync_NonZeroExit_ReturnsCodeAndStandardError()
    {
        var result = await _runner.RunAsync(Shell("[Console]::Error.Write('denied'); exit 3", "printf denied >&2; exit 3"), _ct);
        Assert.Equal((3, "denied"), (result.ExitCode, result.StandardError));
    }

    [Fact]
    public async Task RunAsync_WorkingDirectory_IsTheRequestedOne()
    {
        var result = await _runner.RunAsync(Shell("[Console]::Out.Write((Get-Location).Path)", "pwd"), _ct);
        Assert.Equal(Path.GetFullPath(_dir), Path.GetFullPath(result.StandardOutput.Trim()), ignoreCase: OperatingSystem.IsWindows());
    }

    [Fact]
    public async Task RunAsync_MissingProgram_IsStartFailed()
    {
        BoundedProcessRequest request = new(Path.Combine(_dir, "squill-no-such-program"), [], null, _dir, TimeSpan.FromSeconds(5), 100);
        var ex = await Assert.ThrowsAsync<BoundedProcessException>(() => _runner.RunAsync(request, _ct));
        Assert.Equal(BoundedProcessFailure.StartFailed, ex.Failure);
    }

    [Fact]
    public async Task RunAsync_ShellMetacharactersInArguments_ReachTheProgramUnchanged()
    {
        const string argument = "a & b ; | < > $x %PATH% `c`";
        var script = Path.Combine(_dir, OperatingSystem.IsWindows() ? "echo.ps1" : "echo.sh");
        await File.WriteAllTextAsync(script, OperatingSystem.IsWindows() ? "[Console]::Out.Write($args[0])" : "printf '%s' \"$1\"", _ct);
        BoundedProcessRequest request = OperatingSystem.IsWindows()
            ? new("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, argument], null, _dir, TimeSpan.FromSeconds(60), 1000)
            : new("sh", [script, argument], null, _dir, TimeSpan.FromSeconds(60), 1000);
        Assert.Equal(argument, (await _runner.RunAsync(request, _ct)).StandardOutput);
    }

    private Task<BoundedProcessResult> RunSleeperTree(string pidFile, TimeSpan timeout, CancellationToken ct) => _runner.RunAsync(Shell(
        $"$p=Start-Process powershell.exe -ArgumentList '-NoProfile','-Command','Start-Sleep 120' -PassThru; Set-Content '{pidFile}' $p.Id; Start-Sleep 120",
        $"sleep 120 & echo $! > '{pidFile}'; wait") with { Timeout = timeout }, ct);

    private async Task AssertSleeperGoneAsync(string pidFile)
    {
        var pid = int.Parse((await File.ReadAllTextAsync(pidFile, _ct)).Trim(), System.Globalization.CultureInfo.InvariantCulture);
        for (var i = 0; i < 100 && ProcessAlive(pid); i++)
            await Task.Delay(100, _ct);
        Assert.False(ProcessAlive(pid));
    }

    private static bool ProcessAlive(int pid)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    [Fact]
    public async Task RunAsync_Timeout_KillsTheWholeTree()
    {
        var pidFile = Path.Combine(_dir, "timeout.pid");
        var ex = await Assert.ThrowsAsync<BoundedProcessException>(() => RunSleeperTree(pidFile, TimeSpan.FromSeconds(25), _ct));
        Assert.Equal(BoundedProcessFailure.TimedOut, ex.Failure);
        await AssertSleeperGoneAsync(pidFile);
    }

    [Fact]
    public async Task RunAsync_Cancellation_ThrowsAndKillsTheWholeTree()
    {
        var pidFile = Path.Combine(_dir, "cancel.pid");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_ct);
        var run = RunSleeperTree(pidFile, TimeSpan.FromSeconds(120), cts.Token);
        for (var i = 0; i < 300 && !(File.Exists(pidFile) && new FileInfo(pidFile).Length > 0); i++)
            await Task.Delay(100, _ct);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        await AssertSleeperGoneAsync(pidFile);
    }

    [Theory]
    [InlineData("a&b")]
    [InlineData("a\"b")]
    [InlineData("100%")]
    public async Task RunAsync_BatchFileWithUnsafeArgument_IsRefusedBeforeStarting(string argument)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Batch files exist on Windows only.");
        var marker = Path.Combine(_dir, "started.txt");
        var cmd = Path.Combine(_dir, "tool.cmd");
        await File.WriteAllTextAsync(cmd, $"@echo off\r\necho x> \"{marker}\"\r\n", _ct);
        var ex = await Assert.ThrowsAsync<BoundedProcessException>(() => _runner.RunAsync(new(cmd, [argument], null, _dir, TimeSpan.FromSeconds(30), 100), _ct));
        Assert.Equal((BoundedProcessFailure.UnsafeArgument, false), (ex.Failure, File.Exists(marker)));
    }

    [Fact]
    public async Task RunAsync_BatchFileWithPlainFlagsAndEmptyArgument_Runs()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Batch files exist on Windows only.");
        var cmd = Path.Combine(_dir, "tool.cmd");
        await File.WriteAllTextAsync(cmd, "@echo off\r\necho [%1]\r\n", _ct);
        var result = await _runner.RunAsync(new(cmd, ["--model", "x-1", ""], null, _dir, TimeSpan.FromSeconds(30), 100), _ct);
        Assert.Equal((0, "[--model]"), (result.ExitCode, result.StandardOutput.Trim()));
    }
}
