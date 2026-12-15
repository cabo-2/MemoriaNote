#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Parsing;
using System.IO;
using System.Linq;
using MemoriaNote.Cli.Completion;

namespace MemoriaNote.Cli.Commands;

internal static class CompletionCandidateCommandFactory
{
    internal const int MaximumQueryDeadlineMilliseconds = 5000;

    internal static Command Create(
        RootCommand root,
        CliCommandMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(metadata);

        var protocol = new Option<int?>("--protocol")
        {
            Description = "Candidate protocol version",
            Arity = ArgumentArity.ExactlyOne
        };
        var current = new Option<int?>("--current")
        {
            Description = "Zero-based index of the token being completed",
            Arity = ArgumentArity.ExactlyOne
        };
        var queryDeadline = new Option<int?>("--query-deadline-ms")
        {
            Description =
                "Read-only candidate query deadline in milliseconds " +
                $"(default: {CompletionCandidateProvider.DefaultDeadlineMilliseconds})",
            HelpName = "milliseconds",
            Arity = ArgumentArity.ExactlyOne
        };
        var tokens = new Argument<string[]>("token")
        {
            Description = "Semantic command-line tokens",
            Arity = ArgumentArity.OneOrMore,
            CustomParser = result => result.Tokens
                .Select(token => token.Value)
                .ToArray()
        };
        var command = new Command(
            "candidates",
            "Provide bounded dynamic completion candidates")
        {
            Hidden = true
        };
        command.Options.Add(protocol);
        command.Options.Add(current);
        command.Options.Add(queryDeadline);
        command.Arguments.Add(tokens);
        command.Validators.Add(result =>
        {
            if (HasInvalidIntegerValue(
                result,
                protocol,
                current,
                queryDeadline))
            {
                return;
            }

            var protocolValue = result.GetValue(protocol);
            if (protocolValue != CompletionCandidateProtocol.Version)
            {
                result.AddError(
                    $"The completion protocol must be " +
                    $"{CompletionCandidateProtocol.Version}.");
            }

            var tokenValues = result.GetValue(tokens) ?? [];
            var currentValue = result.GetValue(current);
            if (currentValue is null ||
                currentValue < 1 ||
                currentValue > tokenValues.Length)
            {
                result.AddError(
                    "The completion cursor must identify a token after the executable.");
            }

            var queryDeadlineValue = result.GetValue(queryDeadline);
            if (queryDeadlineValue is <= 0 or > MaximumQueryDeadlineMilliseconds)
            {
                result.AddError(
                    "The completion query deadline must be between 1 and " +
                    $"{MaximumQueryDeadlineMilliseconds} milliseconds.");
            }
        });
        command.SetAction(async (result, cancellationToken) =>
        {
            try
            {
                var queryDeadlineValue = result.GetValue(queryDeadline);
                var provider = new CompletionCandidateProvider(
                    new CompletionContextResolver(root, metadata),
                    CompletionReadOperations.CreateDefault(),
                    queryDeadlineValue.HasValue
                        ? TimeSpan.FromMilliseconds(queryDeadlineValue.Value)
                        : null);
                var tokenValues = CompleteCurrentToken(
                    result.GetValue(tokens)!,
                    result.GetValue(current)!.Value);
                var candidates = await provider.QueryAsync(
                        Directory.GetCurrentDirectory(),
                        tokenValues,
                        result.GetValue(current)!.Value,
                        cancellationToken)
                    .ConfigureAwait(false);
                var response = CompletionCandidateProtocol.Serialize(candidates);
                result.InvocationConfiguration.Output.Write(response);
                return (int)CliExitCode.Success;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return (int)CliExitCode.Canceled;
            }
            catch (Exception)
            {
                return (int)CliExitCode.Unexpected;
            }
        });
        return command;
    }

    private static bool HasInvalidIntegerValue(
        CommandResult result,
        params Option<int?>[] options)
    {
        foreach (var option in options)
        {
            var optionResult = result.GetResult(option);
            if (optionResult is null || optionResult.IdentifierTokenCount == 0)
                continue;

            if (optionResult.Tokens.Count != 1 ||
                !int.TryParse(optionResult.Tokens[0].Value, out _))
            {
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<string> CompleteCurrentToken(
        IReadOnlyList<string> tokens,
        int currentIndex)
    {
        if (currentIndex < tokens.Count)
            return tokens;

        return tokens.Append(string.Empty).ToArray();
    }
}
