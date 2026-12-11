using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Cli.Transfer;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Commands
{
    internal sealed class PutCommandHandler
    {
        readonly CliCommandExecutor _executor;
        readonly NotebookTargetResolver _targetResolver;
        readonly ISingleFileTextTransferFileSystem _fileSystem;
        readonly ICommandOutput _output;

        internal PutCommandHandler(
            CliCommandExecutor executor,
            NotebookTargetResolver targetResolver,
            ISingleFileTextTransferFileSystem fileSystem,
            ICommandOutput output)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
            _targetResolver = targetResolver ??
                throw new ArgumentNullException(nameof(targetResolver));
            _fileSystem = fileSystem ??
                throw new ArgumentNullException(nameof(fileSystem));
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

                var targetResult = await _targetResolver.ResolveAsync(
                        HumanInvocationTargetRequestFactory.Create(
                            workspaceOption,
                            notebookOption),
                        token)
                    .ConfigureAwait(false);
                if (!targetResult.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToNotebookTargetResult(
                        targetResult.Failure);
                }

                await using var session = targetResult.Value;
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

    internal sealed class GetCommandHandler
    {
        readonly CliCommandExecutor _executor;
        readonly NotebookTargetResolver _targetResolver;
        readonly ISingleFileTextTransferFileSystem _fileSystem;
        readonly ICommandOutput _output;

        internal GetCommandHandler(
            CliCommandExecutor executor,
            NotebookTargetResolver targetResolver,
            ISingleFileTextTransferFileSystem fileSystem,
            ICommandOutput output)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
            _targetResolver = targetResolver ??
                throw new ArgumentNullException(nameof(targetResolver));
            _fileSystem = fileSystem ??
                throw new ArgumentNullException(nameof(fileSystem));
            _output = output ?? throw new ArgumentNullException(nameof(output));
        }

        internal Task<int> ExecuteAsync(
            string workspaceOption,
            string notebookOption,
            string pageName,
            string file,
            IEnumerable<string> tagPatterns,
            bool untagged,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(async token =>
            {
                if (string.IsNullOrWhiteSpace(pageName))
                {
                    return CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "A page name is required.");
                }
                if (string.IsNullOrWhiteSpace(file))
                {
                    return CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "An output file is required.");
                }
                if (!PageTagCommandParser.TryCreateFilter(
                    tagPatterns,
                    untagged,
                    out var tagFilter,
                    out var tagFailure))
                {
                    return tagFailure;
                }

                string destinationPath;
                try
                {
                    destinationPath = Path.GetFullPath(file);
                }
                catch (Exception exception) when (
                    CliMessage.IsInvalidPathException(exception))
                {
                    return CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "The output file path is invalid.",
                        exception);
                }

                var selector = PageSelector.FromName(pageName);
                var targetResult = await _targetResolver.ResolveAsync(
                        HumanInvocationTargetRequestFactory.Create(
                            workspaceOption,
                            notebookOption),
                        token)
                    .ConfigureAwait(false);
                if (!targetResult.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToNotebookTargetResult(
                        targetResult.Failure);
                }

                await using var session = targetResult.Value;
                var resolution = await PageTargetResolver.ResolveAsync(
                        session.Pages,
                        selector,
                        tagFilter,
                        token)
                    .ConfigureAwait(false);
                if (!resolution.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToPageTargetResult(
                        resolution.Failure,
                        selector);
                }

                var page = resolution.Value;
                var publication = await _fileSystem.PublishUtf8Async(
                        destinationPath,
                        page.Text ?? string.Empty,
                        token)
                    .ConfigureAwait(false);
                if (!publication.IsSuccess)
                    return PublicationFailure(publication.Error.Value, destinationPath);

                _output.WriteLine(
                    $"Get completed: page={CliMessage.Quote(page.Name)} " +
                    $"({page.PageId.Value:D}), " +
                    $"destination={CliMessage.Quote(destinationPath)}.");
                return CliCommandResult.Success();
            }, cancellationToken);
        }

        static CliCommandResult PublicationFailure(
            TextFilePublicationError error,
            string destinationPath)
        {
            return error switch
            {
                TextFilePublicationError.ParentNotFound => CliCommandResult.Failure(
                    CliErrorKind.NotFound,
                    "The output file parent directory does not exist."),
                TextFilePublicationError.DestinationConflict =>
                    CliCommandResult.Failure(
                        CliErrorKind.Conflict,
                        $"The output destination already exists: " +
                        $"{CliMessage.Quote(destinationPath)}."),
                TextFilePublicationError.IoFailure => CliCommandResult.Failure(
                    CliErrorKind.Storage,
                    "The output file could not be published."),
                _ => throw new ArgumentOutOfRangeException(nameof(error))
            };
        }
    }
}
