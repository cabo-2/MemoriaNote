using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.IO;
using System.Linq;

namespace MemoriaNote.Cli.Commands
{
    /// <summary>Generates stable help text from the production command tree.</summary>
    internal static class CliHelpTextGenerator
    {
        internal static void Generate(
            Command command,
            CliCommandMetadata metadata,
            TextWriter output)
        {
            ArgumentNullException.ThrowIfNull(command);
            ArgumentNullException.ThrowIfNull(metadata);
            ArgumentNullException.ThrowIfNull(output);

            var path = CommandPath(command);
            if (command is RootCommand)
            {
                output.WriteLine(CliProductVersion.Display);
                output.WriteLine();
            }

            if (!string.IsNullOrWhiteSpace(command.Description))
            {
                output.WriteLine(command.Description);
                output.WriteLine();
            }

            output.WriteLine(Usage(command, metadata));

            var arguments = command.Arguments.Where(IsVisible).ToArray();
            if (arguments.Length > 0)
            {
                output.WriteLine();
                output.WriteLine("Arguments:");
                WriteRows(
                    output,
                    arguments.Select(argument => new HelpRow(
                        argument.HelpName ?? argument.Name,
                        argument.Description)));
            }

            var options = ApplicableOptions(command).Where(IsVisible).ToArray();
            if (options.Length > 0)
            {
                output.WriteLine();
                output.WriteLine("Options:");
                WriteRows(
                    output,
                    options.Select(option => new HelpRow(
                        OptionUsage(option),
                        option.Description)));
            }

            var subcommands = command.Subcommands
                .Where(IsVisible)
                .OrderBy(child => child.Name, StringComparer.Ordinal)
                .ToArray();
            if (subcommands.Length > 0)
            {
                output.WriteLine();
                output.WriteLine("Commands:");
                WriteRows(
                    output,
                    subcommands.Select(child => new HelpRow(
                        child.Name,
                        child.Description)));
                output.WriteLine();
                output.WriteLine(
                    $"Run '{path} [command] --help' for more information " +
                    "about a command.");
            }

            if (metadata.TryGetExtendedHelp(command, out var extendedHelp))
            {
                output.WriteLine();
                output.WriteLine(extendedHelp);
            }
        }

        internal static string CommandPath(Command command)
        {
            var names = new Stack<string>();
            for (var current = command; current != null; current = Parent(current))
            {
                names.Push(current is RootCommand root
                    ? root.HelpName
                    : current.Name);
            }
            return string.Join(" ", names);
        }

        internal static IEnumerable<Option> ApplicableOptions(Command command)
        {
            foreach (var option in command.Options)
                yield return option;

            for (var parent = Parent(command); parent != null; parent = Parent(parent))
            {
                foreach (var option in parent.Options.Where(option => option.Recursive))
                    yield return option;
            }
        }

        static string Usage(Command command, CliCommandMetadata metadata)
        {
            if (metadata.TryGetUsage(command, out var usage))
                return usage;

            var parts = new List<string>
            {
                "Usage:",
                CommandPath(command)
            };
            if (command.Subcommands.Any(IsVisible))
                parts.Add("[command]");
            parts.Add("[options]");
            foreach (var argument in command.Arguments.Where(IsVisible))
            {
                var name = "<" + (argument.HelpName ?? argument.Name) + ">";
                if (argument.Arity.MinimumNumberOfValues == 0)
                    name = "[" + name + "]";
                parts.Add(name);
            }
            return string.Join(" ", parts);
        }

        static void WriteRows(TextWriter output, IEnumerable<HelpRow> rows)
        {
            var materialized = rows.ToArray();
            if (materialized.Length == 0)
                return;
            var width = materialized.Max(row => row.Label.Length);
            foreach (var row in materialized)
            {
                output.Write("  ");
                output.Write(row.Label.PadRight(width));
                if (!string.IsNullOrWhiteSpace(row.Description))
                {
                    output.Write("  ");
                    output.Write(row.Description);
                }
                output.WriteLine();
            }
        }

        static string OptionUsage(Option option)
        {
            var names = option.Aliases
                .Append(option.Name)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name.Length)
                .ThenBy(name => name, StringComparer.Ordinal);
            var usage = string.Join("|", names);
            if (option.Arity.MaximumNumberOfValues > 0)
                usage += " <" + (option.HelpName ?? TrimPrefix(option.Name)) + ">";
            return usage;
        }

        static string TrimPrefix(string name)
        {
            return name.TrimStart('-', '/');
        }

        static Command Parent(Command command)
        {
            return command.Parents.OfType<Command>().SingleOrDefault();
        }

        static bool IsVisible(Symbol symbol)
        {
            return !symbol.Hidden;
        }

        readonly record struct HelpRow(string Label, string Description);
    }

    internal sealed class CliHelpAction : SynchronousCommandLineAction
    {
        readonly CliCommandMetadata _metadata;

        internal CliHelpAction(CliCommandMetadata metadata)
        {
            _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        }

        public override int Invoke(ParseResult parseResult)
        {
            CliHelpTextGenerator.Generate(
                parseResult.CommandResult.Command,
                _metadata,
                parseResult.InvocationConfiguration.Output);
            return (int)CliExitCode.Success;
        }
    }

    internal sealed class CliVersionAction : SynchronousCommandLineAction
    {
        public override bool ClearsParseErrors => true;

        public override int Invoke(ParseResult parseResult)
        {
            parseResult.InvocationConfiguration.Output.WriteLine(
                CliProductVersion.Display);
            return (int)CliExitCode.Success;
        }
    }
}
