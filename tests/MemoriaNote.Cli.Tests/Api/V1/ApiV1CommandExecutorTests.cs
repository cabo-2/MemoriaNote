using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 execution, common failure mapping, and publication.</summary>
[TestFixture]
public sealed class ApiV1CommandExecutorTests
{
    /// <summary>Verifies a successful operation publishes its exact response and exit.</summary>
    [Test]
    public async Task ExecuteAsync_Success_ReturnsResponseExitStatus()
    {
        using var fixture = new ExecutorFixture();

        var exit = await fixture.ExecuteAsync(_ => Task.FromResult(
            new ApiV1Response<ApiV1EmptyData>(
                ApiV1OperationCatalog.WorkspaceStatus,
                ApiV1Outcome.Success,
                ApiV1ExitStatus.Success,
                new ApiV1EmptyData())));

        using var document = JsonDocument.Parse(fixture.Output.ToString());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.Zero);
            Assert.That(document.RootElement.GetProperty("outcome").GetString(),
                Is.EqualTo("success"));
            Assert.That(fixture.Output.ToString(), Does.EndWith("\n"));
        }
    }

    /// <summary>Verifies caller cancellation maps to a complete canceled response.</summary>
    [Test]
    public async Task ExecuteAsync_Canceled_ReturnsExit130()
    {
        using var fixture = new ExecutorFixture();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exit = await fixture.ExecuteAsync(
            _ => throw new InvalidOperationException("The body must not run."),
            cancellation.Token);

        AssertFailure(fixture.Output.ToString(), "canceled", 130, "operation.canceled");
        Assert.That(exit, Is.EqualTo(130));
    }

    /// <summary>Verifies cancellation before private serialization replaces success.</summary>
    [Test]
    public async Task ExecuteAsync_CanceledAfterBody_ReturnsCanceledWithoutSuccessDocument()
    {
        using var fixture = new ExecutorFixture();
        using var cancellation = new CancellationTokenSource();

        var exit = await fixture.ExecuteAsync(
            _ =>
            {
                cancellation.Cancel();
                return Task.FromResult(new ApiV1Response<ApiV1EmptyData>(
                    ApiV1OperationCatalog.WorkspaceStatus,
                    ApiV1Outcome.Success,
                    ApiV1ExitStatus.Success,
                    new ApiV1EmptyData()));
            },
            cancellation.Token);

        AssertFailure(fixture.Output.ToString(), "canceled", 130, "operation.canceled");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.EqualTo(130));
            Assert.That(
                fixture.Output.ToString().Count(character => character == '\n'),
                Is.EqualTo(1));
        }
    }

    /// <summary>Verifies predictable infrastructure exceptions use common classifications.</summary>
    [TestCase(typeof(IOException), 5, "storage.failure")]
    [TestCase(typeof(TimeoutException), 5, "operation.timeout")]
    [TestCase(typeof(InvalidOperationException), 1, "internal.unexpected")]
    public async Task ExecuteAsync_UnhandledFailure_UsesSafeCommonError(
        Type exceptionType,
        int expectedExit,
        string expectedCode)
    {
        using var fixture = new ExecutorFixture();
        var exception = (Exception)Activator.CreateInstance(
            exceptionType,
            "private provider diagnostic")!;

        var exit = await fixture.ExecuteAsync(_ => throw exception);

        AssertFailure(fixture.Output.ToString(), "failure", expectedExit, expectedCode);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.EqualTo(expectedExit));
            Assert.That(
                fixture.Output.ToString(),
                Does.Not.Contain("private provider diagnostic"));
        }
    }

    /// <summary>Verifies a mismatched operation is rejected as an internal failure.</summary>
    [Test]
    public async Task ExecuteAsync_MismatchedOperation_ReturnsUnexpectedFailure()
    {
        using var fixture = new ExecutorFixture();

        var exit = await fixture.ExecuteAsync(_ => Task.FromResult(
            new ApiV1Response<ApiV1EmptyData>(
                ApiV1OperationCatalog.NotebooksList,
                ApiV1Outcome.Success,
                ApiV1ExitStatus.Success,
                new ApiV1EmptyData())));

        AssertFailure(
            fixture.Output.ToString(),
            "failure",
            1,
            "internal.unexpected");
        Assert.That(exit, Is.EqualTo(1));
    }

    private static void AssertFailure(
        string json,
        string outcome,
        int exitStatus,
        string code)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.GetProperty("outcome").GetString(), Is.EqualTo(outcome));
            Assert.That(root.GetProperty("exitStatus").GetInt32(), Is.EqualTo(exitStatus));
            Assert.That(root.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo(code));
        }
    }

    private sealed class ExecutorFixture : IDisposable
    {
        private readonly string _temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            $"MemoriaNote.ApiV1CommandExecutorTests-{Guid.NewGuid():N}");
        private readonly TemporaryFileStore _temporaryFiles;

        internal ExecutorFixture()
        {
            _temporaryFiles = new TemporaryFileStore(_temporaryDirectory);
            Executor = new ApiV1CommandExecutor(
                new ApiV1DocumentWriter(_temporaryFiles),
                NullLogger<ApiV1CommandExecutor>.Instance);
        }

        internal ApiV1CommandExecutor Executor { get; }

        internal StringWriter Output { get; } = new();

        internal Task<int> ExecuteAsync(
            Func<CancellationToken, Task<ApiV1Response<ApiV1EmptyData>>> body,
            CancellationToken cancellationToken = default) =>
            Executor.ExecuteAsync(
                ApiV1OperationCatalog.WorkspaceStatus,
                Output,
                ApiV1JsonSerializerContext.Default.EmptyDataResponse,
                body,
                cancellationToken);

        public void Dispose()
        {
            Output.Dispose();
            _temporaryFiles.Dispose();
            if (Directory.Exists(_temporaryDirectory))
                Directory.Delete(_temporaryDirectory, recursive: true);
        }
    }
}
