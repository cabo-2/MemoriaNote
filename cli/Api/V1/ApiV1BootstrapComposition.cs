#nullable enable

using System;
using System.IO;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Composes API framing without loading user configuration or human services.</summary>
internal sealed class ApiV1BootstrapComposition : IDisposable
{
    private readonly ITemporaryFileStore _temporaryFileStore;

    private ApiV1BootstrapComposition(ITemporaryFileStore temporaryFileStore)
    {
        _temporaryFileStore = temporaryFileStore;
        ParseErrorResponder = new ApiV1ParseErrorResponder(
            new ApiV1DocumentWriter(temporaryFileStore));
    }

    internal ApiV1ParseErrorResponder ParseErrorResponder { get; }

    internal static ApiV1BootstrapComposition CreateDefault()
    {
        var temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            ApplicationPaths.ApplicationName,
            "cli-api-v1");
        return new ApiV1BootstrapComposition(
            new TemporaryFileStore(temporaryDirectory));
    }

    public void Dispose()
    {
        _temporaryFileStore.Dispose();
    }
}
