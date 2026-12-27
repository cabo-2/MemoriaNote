using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies the public completion script in actual PowerShell 7.</summary>
[TestFixture]
[Category("Process")]
public sealed class PowerShellCompletionAdapterTests
{
    static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(15);
    const string IntegrationQueryDeadlineMilliseconds = "2000";

    /// <summary>Verifies the actual shell meets the supported minimum version.</summary>
    [Test]
    public void PowerShellHost_IsSupportedVersion()
    {
        var result = RunPowerShellCommand(
            "$PSVersionTable.PSVersion.ToString()",
            workingDirectory: Path.GetTempPath());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                Version.Parse(result.StandardOutput.Trim()),
                Is.GreaterThanOrEqualTo(new Version(7, 6)));
        }
    }

    /// <summary>Verifies static, fixed, native, and dynamic completion.</summary>
    [Test]
    public async Task PublicScript_TabExpansion2_ReturnsRepresentativeCandidates()
    {
        using var harness = new CliProcessHarness();
        AssertSucceeded(await harness.RunAsync("create", "work"));
        AssertSucceeded(await harness.RunAsync("create", "team $x 'quote' 日本"));
        Directory.CreateDirectory(Path.Combine(harness.WorkingDirectory, "source folder"));
        await File.WriteAllTextAsync(
            Path.Combine(harness.WorkingDirectory, "input file.txt"),
            "body",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        AssertSucceeded(await harness.RunAsync("use", "work"));
        AssertSucceeded(await harness.RunAsync(
            "put",
            "input file.txt",
            "--name",
            "project-*",
            "--tag",
            "active"));
        var completionPath = await GenerateCompletionScript(harness);

        var root = RunCompletion(harness, completionPath, "mn co");
        var fixedValue = RunCompletion(harness, completionPath, "mn ls --sort u");
        var notebook = RunCompletion(harness, completionPath, "mn use te");
        var tag = RunCompletion(harness, completionPath, "mn ls --tag act");
        var taggedPage = RunCompletion(
            harness,
            completionPath,
            "mn ls --tag active pro");
        var pageId = RunCompletion(harness, completionPath, "mn cat --id ");
        var file = RunCompletion(harness, completionPath, "mn put inp");
        var directory = RunCompletion(
            harness,
            completionPath,
            "mn --workspace source");
        var executable = RunCompletion(
            harness,
            completionPath,
            "mn new draft --editor pws");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                root.Matches.Select(match => match.CompletionText),
                Does.Contain("completion"));
            Assert.That(
                fixedValue.Matches.Select(match => match.CompletionText),
                Does.Contain("updated"));
            Assert.That(
                notebook.Matches.Any(match =>
                    match.CompletionText == "'team $x ''quote'' 日本.mnote'" &&
                    match.ListItemText == "team $x 'quote' 日本.mnote"),
                Is.True,
                "Actual notebook matches:" + Environment.NewLine +
                string.Join(Environment.NewLine, notebook.Matches));
            Assert.That(
                tag.Matches.Select(match => match.ListItemText),
                Does.Contain("active"));
            Assert.That(
                taggedPage.Matches.Select(match => match.ListItemText),
                Does.Contain("project-*"));
            Assert.That(
                pageId.Matches.Any(match =>
                    match.ResultType == "ParameterValue" &&
                    match.ToolTip.Contains("project-*", StringComparison.Ordinal)),
                Is.True);
            Assert.That(
                file.Matches.Any(match =>
                    match.CompletionText.Contains(
                        "input file.txt",
                        StringComparison.Ordinal)),
                Is.True);
            Assert.That(
                directory.Matches.Any(match =>
                    match.CompletionText.Contains(
                        "source folder",
                        StringComparison.Ordinal)),
                Is.True);
            Assert.That(
                executable.Matches.Any(match =>
                    match.CompletionText.Contains(
                        "pwsh",
                        StringComparison.OrdinalIgnoreCase)),
                Is.True);
        }
    }

    /// <summary>Verifies an alias or function cannot replace the provider application.</summary>
    [Test]
    public async Task PublicScript_FunctionNamedMn_DoesNotReplaceProviderApplication()
    {
        using var harness = new CliProcessHarness();
        AssertSucceeded(await harness.RunAsync("create", "work"));
        var completionPath = await GenerateCompletionScript(harness);

        var result = RunCompletion(
            harness,
            completionPath,
            "mn use wo",
            defineSpoofingFunction: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                result.Matches.Select(match => match.ListItemText),
                Does.Contain("work.mnote"));
        }
    }

    /// <summary>Verifies re-sourcing replaces rather than duplicates registration.</summary>
    [Test]
    public async Task PublicScript_RepeatedDotSource_DoesNotDuplicateCandidates()
    {
        using var harness = new CliProcessHarness();
        AssertSucceeded(await harness.RunAsync("create", "work"));
        var completionPath = await GenerateCompletionScript(harness);

        var once = RunCompletion(harness, completionPath, "mn use wo");
        var twice = RunCompletion(
            harness,
            completionPath,
            "mn use wo",
            sourceCount: 2);

        Assert.That(twice.Matches, Is.EqualTo(once.Matches));
    }

    /// <summary>Verifies zero dynamic results retain shell-native fallback.</summary>
    [Test]
    public async Task PublicScript_MissingProvider_AllowsFileSystemFallback()
    {
        using var harness = new CliProcessHarness();
        await File.WriteAllTextAsync(
            Path.Combine(harness.WorkingDirectory, "fallback.txt"),
            "fallback",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var completionPath = await GenerateCompletionScript(harness);

        var result = RunCompletion(
            harness,
            completionPath,
            "mn use fall",
            includeApplicationOnPath: false);

        Assert.That(
            result.Matches.Any(match =>
                match.CompletionText.Contains(
                    "fallback.txt",
                    StringComparison.Ordinal)),
            Is.True);
    }

    /// <summary>Verifies unsafe expressions do not invoke the provider.</summary>
    [Test]
    public async Task PublicScript_ExpandableExpression_DoesNotInvokeProvider()
    {
        using var harness = new CliProcessHarness();
        AssertSucceeded(await harness.RunAsync("create", "work"));
        var completionPath = await GenerateCompletionScript(harness);

        var result = RunCompletion(
            harness,
            completionPath,
            "mn use \"$unsafe\"");

        Assert.That(
            result.Matches.Any(match =>
                match.ListItemText == "work.mnote" &&
                match.ResultType == "ParameterValue"),
            Is.False,
            "Unsafe input must not produce a Memoria Note provider candidate.");
    }

    static async Task<string> GenerateCompletionScript(CliProcessHarness harness)
    {
        // Keep shell semantics independent of framework-dependent process startup
        // and concurrent CI load. Default-deadline behavior is covered separately.
        var generated = await harness.RunAsync(
            "completion",
            "powershell",
            "--query-deadline-ms",
            IntegrationQueryDeadlineMilliseconds);
        AssertSucceeded(generated);
        var path = Path.Combine(harness.TemporaryDirectory, "mn-completion.ps1");
        await File.WriteAllBytesAsync(path, generated.StandardOutputBytes);
        return path;
    }

    static PowerShellCompletionResult RunCompletion(
        CliProcessHarness harness,
        string completionPath,
        string input,
        int sourceCount = 1,
        bool defineSpoofingFunction = false,
        bool includeApplicationOnPath = true)
    {
        var driverPath = Path.Combine(harness.TemporaryDirectory, "driver.ps1");
        File.WriteAllText(
            driverPath,
            DriverScript,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var startInfo = CreatePowerShellStartInfo(harness.WorkingDirectory);
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(driverPath);
        ApplyHarnessEnvironment(startInfo, harness, includeApplicationOnPath);
        startInfo.Environment["MN_TEST_COMPLETION_SCRIPT"] = completionPath;
        startInfo.Environment["MN_TEST_INPUT"] = input;
        startInfo.Environment["MN_TEST_CURSOR"] = input.Length.ToString();
        startInfo.Environment["MN_TEST_SOURCE_COUNT"] = sourceCount.ToString();
        if (defineSpoofingFunction)
            startInfo.Environment["MN_TEST_DEFINE_FUNCTION"] = "1";

        var processResult = RunProcess(startInfo);
        Assert.That(processResult.ExitCode, Is.Zero, processResult.StandardError);
        Assert.That(processResult.StandardError, Is.Empty);
        return ParseCompletionResult(
            processResult.StandardOutput,
            processResult.StandardError);
    }

    static PowerShellCompletionResult ParseCompletionResult(
        string json,
        string standardError)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var matches = root.GetProperty("Matches")
            .EnumerateArray()
            .Select(match => new PowerShellMatch(
                match.GetProperty("CompletionText").GetString() ?? string.Empty,
                match.GetProperty("ListItemText").GetString() ?? string.Empty,
                match.GetProperty("ResultType").GetString() ?? string.Empty,
                match.GetProperty("ToolTip").GetString() ?? string.Empty))
            .ToArray();
        return new PowerShellCompletionResult(
            root.GetProperty("ReplacementIndex").GetInt32(),
            root.GetProperty("ReplacementLength").GetInt32(),
            matches)
        {
            StandardError = standardError
        };
    }

    static void ApplyHarnessEnvironment(
        ProcessStartInfo startInfo,
        CliProcessHarness harness,
        bool includeApplicationOnPath)
    {
        startInfo.Environment["APPDATA"] = harness.ApplicationDataRoot;
        startInfo.Environment["XDG_CONFIG_HOME"] = harness.ApplicationDataRoot;
        startInfo.Environment["MEMORIA_NOTE_APPLICATION_DATA_DIRECTORY"] =
            harness.ApplicationDataDirectory;
        startInfo.Environment["DOTNET_CLI_HOME"] = harness.DotNetHomeDirectory;
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["TMPDIR"] = harness.TemporaryDirectory;
        startInfo.Environment["TMP"] = harness.TemporaryDirectory;
        startInfo.Environment["TEMP"] = harness.TemporaryDirectory;
        if (includeApplicationOnPath)
        {
            startInfo.Environment["PATH"] =
                Path.GetDirectoryName(GetCliExecutablePath()) +
                Path.PathSeparator +
                Environment.GetEnvironmentVariable("PATH");
        }
    }

    static ProcessStartInfo CreatePowerShellStartInfo(string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("PWSH_HOST_PATH") ?? "pwsh",
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("-NoLogo");
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        return startInfo;
    }

    static ProcessResult RunPowerShellCommand(string command, string workingDirectory)
    {
        var startInfo = CreatePowerShellStartInfo(workingDirectory);
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(command);
        return RunProcess(startInfo);
    }

    static ProcessResult RunProcess(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo) ??
            throw new InvalidOperationException("pwsh could not be started.");
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(ProcessTimeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("The PowerShell completion test timed out.");
        }

        return new ProcessResult(
            process.ExitCode,
            standardOutput.GetAwaiter().GetResult(),
            standardError.GetAwaiter().GetResult());
    }

    static string GetCliExecutablePath()
    {
        var assemblyPath = Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "CliAssemblyPath")
            .Value;
        if (string.IsNullOrWhiteSpace(assemblyPath))
            throw new InvalidOperationException("The CLI assembly path is unavailable.");
        var path = Path.Combine(
            Path.GetDirectoryName(assemblyPath)!,
            OperatingSystem.IsWindows() ? "mn.exe" : "mn");
        if (!File.Exists(path))
            throw new FileNotFoundException("The CLI app host was not built.", path);
        return path;
    }

    static void AssertSucceeded(CliProcessResult result)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
        }
    }

    const string DriverScript = """
        $ErrorActionPreference = 'Stop'
        if ($PSVersionTable.PSVersion -lt [version]'7.6') {
            throw "PowerShell 7.6 or later is required for this test."
        }
        if ($env:MN_TEST_DEFINE_FUNCTION -eq '1') {
            function global:mn { throw 'function-called' }
        }
        $sourceCount = [int]$env:MN_TEST_SOURCE_COUNT
        for ($index = 0; $index -lt $sourceCount; $index++) {
            . $env:MN_TEST_COMPLETION_SCRIPT
        }
        $completion = TabExpansion2 `
            -inputScript $env:MN_TEST_INPUT `
            -cursorColumn ([int]$env:MN_TEST_CURSOR)
        $matches = @($completion.CompletionMatches | ForEach-Object {
            [ordered]@{
                CompletionText = [string]$_.CompletionText
                ListItemText = [string]$_.ListItemText
                ResultType = [string]$_.ResultType
                ToolTip = [string]$_.ToolTip
            }
        })
        [ordered]@{
            ReplacementIndex = $completion.ReplacementIndex
            ReplacementLength = $completion.ReplacementLength
            Matches = $matches
        } | ConvertTo-Json -Depth 4 -Compress -EscapeHandling EscapeNonAscii
        """;

    sealed record ProcessResult(
        int ExitCode,
        string StandardOutput,
        string StandardError);

    sealed record PowerShellCompletionResult(
        int ReplacementIndex,
        int ReplacementLength,
        PowerShellMatch[] Matches)
    {
        internal string StandardError { get; init; } = string.Empty;
    }

    sealed record PowerShellMatch(
        string CompletionText,
        string ListItemText,
        string ResultType,
        string ToolTip);
}
