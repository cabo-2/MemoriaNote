using System;
using System.Collections.Generic;
using System.Linq;
using MemoriaNote.Application;

namespace MemoriaNote.Cli.Commands
{
    internal static class PageTagCommandParser
    {
        internal static bool TryCreateFilter(
            IEnumerable<string> patterns,
            bool untagged,
            out NotebookPageTagFilter filter,
            out CliCommandResult failure)
        {
            var values = patterns?.ToArray() ?? Array.Empty<string>();
            if (values.Length == 0 && !untagged)
            {
                filter = null;
                failure = null;
                return true;
            }

            var validated = NotebookPageTagValidator.ValidateFilter(
                new NotebookPageTagFilter(values, untagged));
            if (!validated.IsSuccess)
            {
                filter = null;
                failure = NotebookApplicationFailureMapper.ToCliResult(
                    validated.Failure);
                return false;
            }

            filter = validated.Value;
            failure = null;
            return true;
        }

        internal static bool TryValidateLabels(
            IEnumerable<string> labels,
            out IReadOnlyList<string> canonicalLabels,
            out CliCommandResult failure)
        {
            var validated = NotebookPageTagValidator.ValidateLabels(
                labels?.ToArray() ?? Array.Empty<string>());
            if (!validated.IsSuccess)
            {
                canonicalLabels = null;
                failure = NotebookApplicationFailureMapper.ToCliResult(
                    validated.Failure);
                return false;
            }

            canonicalLabels = validated.Value;
            failure = null;
            return true;
        }
    }
}
