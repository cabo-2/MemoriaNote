using System;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli
{
    internal static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            var composition = new Lazy<CliComposition>(CliComposition.CreateDefault);
            var apiComposition = new Lazy<ApiV1Composition>(ApiV1Composition.CreateDefault);
            var originalOutputEncoding = Console.OutputEncoding;
            Console.OutputEncoding = new UTF8Encoding(
                encoderShouldEmitUTF8Identifier: false);
            using var cancellation = new CancellationTokenSource();
            ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                cancellation.Cancel();
            };
            Console.CancelKeyPress += cancelHandler;
            try
            {
                var tree = CliCommandTreeFactory.Create(
                    () => composition.Value.CommandHandlers,
                    ApiV1WorkspaceNotebookCommandFactory.Create(
                            () => apiComposition.Value.WorkspaceNotebookOperations)
                        .Concat(ApiV1PageTagCommandFactory.Create(
                            () => apiComposition.Value.PageTagOperations))
                        .Concat(ApiV1MaintenanceCommandFactory.Create(
                            () => apiComposition.Value.MaintenanceOperations))
                        .Concat(ApiV1ArchiveCommandFactory.Create(
                            () => apiComposition.Value.ArchiveOperations))
                        .Concat(ApiV1MigrationCommandFactory.Create(
                            () => apiComposition.Value.MigrationOperations))
                        .Concat(ApiV1TransferCommandFactory.Create(
                            () => apiComposition.Value.TransferOperations)));
                var parseResult = tree.RootCommand.Parse(
                    args,
                    tree.ParserConfiguration);
                if (parseResult.Errors.Count > 0)
                {
                    var helpRequested = args.Contains(
                        "--help",
                        StringComparer.Ordinal);
                    if (helpRequested && !parseResult.Errors.Any(error =>
                        IsUnrecognized(error.Message)))
                    {
                        CliHelpTextGenerator.Generate(
                            parseResult.CommandResult.Command,
                            tree.Metadata,
                            Console.Out);
                        return (int)CliExitCode.Success;
                    }

                    if (tree.ApiV1Operations.TryGetOperation(
                        parseResult.CommandResult.Command,
                        out _))
                    {
                        using var apiBootstrapComposition =
                            ApiV1BootstrapComposition.CreateDefault();
                        var apiExit = await apiBootstrapComposition.ParseErrorResponder
                            .TryWriteAsync(
                                parseResult,
                                tree.ApiV1Operations,
                                Console.Out,
                                cancellation.Token)
                            .ConfigureAwait(false);
                        if (apiExit.HasValue)
                            return apiExit.Value;
                    }

                    WriteParseErrors(parseResult, Console.Error);
                    return (int)CliExitCode.Validation;
                }

                var invocation = new InvocationConfiguration
                {
                    EnableDefaultExceptionHandler = false,
                    ProcessTerminationTimeout = null,
                    Output = Console.Out,
                    Error = Console.Error
                };
                return await parseResult.InvokeAsync(
                    invocation,
                    cancellation.Token);
            }
            finally
            {
                Console.CancelKeyPress -= cancelHandler;
                if (composition.IsValueCreated)
                    composition.Value.Dispose();
                if (apiComposition.IsValueCreated)
                    apiComposition.Value.Dispose();
                Console.OutputEncoding = originalOutputEncoding;
            }
        }

        static void WriteParseErrors(ParseResult parseResult, TextWriter error)
        {
            var unrecognizedOption = parseResult.Errors
                .Select(parseError => parseError.Message)
                .FirstOrDefault(message => message.StartsWith(
                    "Unrecognized command or argument '--",
                    StringComparison.Ordinal));
            if (unrecognizedOption != null)
            {
                error.WriteLine(
                    "Error: " + CliMessage.AsSentence(
                        unrecognizedOption.Replace(
                            "Unrecognized command or argument",
                            "Unrecognized option",
                            StringComparison.Ordinal)));
                WriteHelpGuidance(error);
                return;
            }

            foreach (var parseError in parseResult.Errors)
            {
                error.WriteLine(
                    $"Error: {CliMessage.AsSentence(FormatParseError(parseError))}");
            }

            if (parseResult.Errors.Any(parseError =>
                RequiresHelpGuidance(parseError.Message)))
            {
                WriteHelpGuidance(error);
            }
        }

        static string FormatParseError(ParseError parseError)
        {
            if (!parseError.Message.StartsWith(
                "Cannot parse argument",
                StringComparison.Ordinal))
            {
                return parseError.Message;
            }

            var argumentResult = parseError.SymbolResult as ArgumentResult;
            var optionResult = parseError.SymbolResult as OptionResult ??
                argumentResult?.Parent as OptionResult;
            var invalidValue = argumentResult?.Tokens.LastOrDefault()?.Value ??
                optionResult?.Tokens.LastOrDefault()?.Value;
            if (invalidValue is null)
                return parseError.Message;

            if (optionResult is not null)
            {
                return $"Invalid value '{invalidValue}' for option " +
                    $"'{optionResult.IdentifierToken.Value}'";
            }

            if (argumentResult is not null)
            {
                var argumentName = argumentResult.Argument.HelpName ??
                    argumentResult.Argument.Name;
                return $"Invalid value '{invalidValue}' for argument " +
                    $"'<{argumentName}>'";
            }

            return parseError.Message;
        }

        static void WriteHelpGuidance(TextWriter error)
        {
            error.WriteLine(
                "Specify --help for a list of available options and commands.");
        }

        static bool IsUnrecognized(string message)
        {
            return message.StartsWith(
                "Unrecognized command or argument",
                StringComparison.Ordinal);
        }

        static bool RequiresHelpGuidance(string message)
        {
            return IsUnrecognized(message) ||
                message.StartsWith("Cannot parse argument", StringComparison.Ordinal) ||
                message.StartsWith("Option '", StringComparison.Ordinal) ||
                message.StartsWith("Required ", StringComparison.Ordinal);
        }
    }
}
