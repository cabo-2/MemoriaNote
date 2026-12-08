using MemoriaNote.Cli.Operations;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Operations;

/// <summary>Verifies the presentation-neutral invocation result and workspace boundary.</summary>
[TestFixture]
public sealed class InvocationBoundaryTests
{
    /// <summary>Verifies success and failure values are mutually exclusive.</summary>
    [Test]
    public void Result_ContainsExactlyOneSuccessOrFailure()
    {
        var success = InvocationResult<string>.Succeeded("value");
        var failure = InvocationResult<string>.Failed(
            new InvocationFailure(
                InvocationFailureCategory.NotFound,
                "target.missing",
                "target"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(success.IsSuccess, Is.True);
            Assert.That(success.Value, Is.EqualTo("value"));
            Assert.That(success.Failure, Is.Null);
            Assert.That(failure.IsSuccess, Is.False);
            Assert.That(failure.Value, Is.Null);
            Assert.That(failure.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.NotFound));
            Assert.That(failure.Failure?.Code, Is.EqualTo("target.missing"));
            Assert.That(failure.Failure?.Detail, Is.EqualTo("target"));
        }
    }

    /// <summary>Verifies callers must provide process context explicitly.</summary>
    [Test]
    public void Request_RequiresExplicitCurrentDirectory()
    {
        Assert.That(
            () => new InvocationTargetRequest(" "),
            Throws.TypeOf<ArgumentException>());
    }

    /// <summary>Verifies workspace resolution uses the supplied current directory.</summary>
    [Test]
    public void WorkspaceResolver_UsesCurrentDirectoryWithoutReadingProcessState()
    {
        using var directory = new TemporaryDirectory();
        var resolver = new WorkspaceTargetResolver();

        var result = resolver.Resolve(new InvocationTargetRequest(directory.Path));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(directory.Path));
        }
    }

    /// <summary>Verifies relative workspace overrides use the supplied base directory.</summary>
    [Test]
    public void WorkspaceResolver_ResolvesRelativeOverrideFromRequestDirectory()
    {
        using var directory = new TemporaryDirectory();
        var workspacePath = System.IO.Path.Combine(directory.Path, "workspace");
        Directory.CreateDirectory(workspacePath);
        var resolver = new WorkspaceTargetResolver();

        var result = resolver.Resolve(
            new InvocationTargetRequest(directory.Path, "workspace"));

        Assert.That(result.Value, Is.EqualTo(workspacePath));
    }

    /// <summary>Verifies file and missing-directory targets remain distinct failures.</summary>
    [Test]
    public void WorkspaceResolver_ClassifiesFileAndMissingDirectory()
    {
        using var directory = new TemporaryDirectory();
        var filePath = System.IO.Path.Combine(directory.Path, "workspace-file");
        File.WriteAllText(filePath, "file");
        var resolver = new WorkspaceTargetResolver();

        var file = resolver.Resolve(
            new InvocationTargetRequest(directory.Path, filePath));
        var missingPath = System.IO.Path.Combine(directory.Path, "missing");
        var missing = resolver.Resolve(
            new InvocationTargetRequest(directory.Path, missingPath));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(file.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Validation));
            Assert.That(file.Failure?.Code, Is.EqualTo(
                InvocationFailureCodes.WorkspacePathNotDirectory));
            Assert.That(file.Failure?.Detail, Is.EqualTo(filePath));
            Assert.That(missing.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.NotFound));
            Assert.That(missing.Failure?.Code, Is.EqualTo(
                InvocationFailureCodes.WorkspaceDirectoryMissing));
            Assert.That(missing.Failure?.Detail, Is.EqualTo(missingPath));
        }
    }

    /// <summary>Verifies malformed paths return a typed validation failure.</summary>
    [Test]
    public void WorkspaceResolver_ClassifiesInvalidPathWithoutThrowing()
    {
        using var directory = new TemporaryDirectory();
        var resolver = new WorkspaceTargetResolver();

        var result = resolver.Resolve(
            new InvocationTargetRequest(directory.Path, "invalid\0path"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Validation));
            Assert.That(result.Failure?.Code, Is.EqualTo(
                InvocationFailureCodes.WorkspacePathInvalid));
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-invocation-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}
