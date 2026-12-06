using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Transfer;

namespace MemoriaNote.Cli
{
    internal sealed class PutCommandHandler
    {
        readonly CliCommandExecutor _executor;
        readonly INotebookTargetSessionResolver _targetResolver;
        readonly ISingleFileTextTransferFileSystem _fileSystem;
        readonly ICommandOutput _output;

        internal PutCommandHandler(
            CliCommandExecutor executor,
            INotebookTargetSessionResolver targetResolver,
            ISingleFileTextTransferFileSystem fileSystem,
            ICommandOutput output)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
            _targetResolver = targetResolver ??
                throw new ArgumentNullException(nameof(targetResolver));
            _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
            _output = output ?? throw new ArgumentNullException(nameof(output));
        }

        internal Task<int> ExecuteAsync(
            string workspaceOption,
            string notebookOption,
            string file,
            string pageName,
            IEnumerable<string> tags,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(async token =>
            {
                if (string.IsNullOrWhiteSpace(file))
                {
                    return CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "An input file is required.");
                }

                string sourcePath;
                try
                {
                    sourcePath = Path.GetFullPath(file);
                }
                catch (Exception exception) when (
                    CliMessage.IsInvalidPathException(exception))
                {
                    return CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "The input file path is invalid.",
                        exception);
                }

                var name = pageName ?? Path.GetFileName(sourcePath);
                var nameFailure = PageCommandFailureMapper.ValidateName(name);
                if (nameFailure != null)
                    return nameFailure;
                if (!PageTagCommandParser.TryValidateLabels(
                    tags,
                    out var canonicalTags,
                    out var tagFailure))
                {
                    return tagFailure;
                }

                await using var session = await _targetResolver.ResolveAsync(
                        workspaceOption,
                        notebookOption,
                        token)
                    .ConfigureAwait(false);
                var read = await _fileSystem.ReadStrictUtf8Async(sourcePath, token)
                    .ConfigureAwait(false);
                if (!read.IsSuccess)
                    return ReadFailure(read.Error.Value);

                var created = await session.Pages.CreateAsync(
                        new NotebookPageCreateRequest(
                            name,
                            read.Text,
                            canonicalTags),
                        token)
                    .ConfigureAwait(false);
                if (!created.IsSuccess)
                {
                    return PageCommandFailureMapper.ToCliResult(
                        PageOperationKind.Create,
                        created.Failure);
                }

                var page = created.Value;
                _output.WriteLine(
                    $"Put completed: source={CliMessage.Quote(sourcePath)}, " +
                    $"page={CliMessage.Quote(page.Name)} " +
                    $"({page.PageId.Value:D}), tags={page.Tags.Count}.");
                return CliCommandResult.Success();
            }, cancellationToken);
        }

        static CliCommandResult ReadFailure(TextFileReadError error)
        {
            return error switch
            {
                TextFileReadError.NotFound => CliCommandResult.Failure(
                    CliErrorKind.NotFound,
                    "The input file does not exist."),
                TextFileReadError.UnsupportedEntryType => CliCommandResult.Failure(
                    CliErrorKind.Validation,
                    "The input path must be a regular file and cannot be a symbolic link."),
                TextFileReadError.InvalidUtf8 => CliCommandResult.Failure(
                    CliErrorKind.Validation,
                    "The input file must contain valid UTF-8 text."),
                TextFileReadError.IoFailure => CliCommandResult.Failure(
                    CliErrorKind.Storage,
                    "The input file could not be read."),
                _ => throw new ArgumentOutOfRangeException(nameof(error))
            };
        }
    }
}
