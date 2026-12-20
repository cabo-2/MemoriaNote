#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Linq;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Registers API v1 page and tag command leaves.</summary>
internal static class ApiV1PageTagCommandFactory
{
    internal static IReadOnlyList<ApiV1OperationRegistration> Create(
        Func<ApiV1PageTagOperations> getOperations)
    {
        ArgumentNullException.ThrowIfNull(getOperations);
        return
        [
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.PagesCreate,
                "Create a page from strict UTF-8 standard input",
                (command, metadata) => ConfigurePageCreate(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.PagesUpdate,
                "Replace a page body using optimistic concurrency",
                (command, metadata) => ConfigurePageUpdate(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.PagesGet,
                "Read one complete page snapshot",
                (command, metadata) => ConfigurePageGet(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.PagesList,
                "List body-free page summaries",
                (command, metadata) => ConfigurePageList(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.PagesFind,
                "Search authoritative page bodies",
                (command, metadata) => ConfigurePageFind(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.PagesRename,
                "Rename a page using optimistic concurrency",
                (command, metadata) => ConfigurePageRename(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.PagesDelete,
                "Dry-run or explicitly delete one page",
                (command, metadata) => ConfigurePageDelete(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.TagsList,
                "List canonical tags and usage counts",
                (command, metadata) => ConfigureTagList(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.TagsGet,
                "Read the canonical tags for one page",
                (command, metadata) => ConfigureTagGet(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.TagsAdd,
                "Add tags to one page",
                (command, metadata) => ConfigureTagMutation(
                    command, metadata, getOperations, ApiV1OperationCatalog.TagsAdd)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.TagsRemove,
                "Remove tags from one page",
                (command, metadata) => ConfigureTagMutation(
                    command, metadata, getOperations, ApiV1OperationCatalog.TagsRemove)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.TagsReplace,
                "Replace all tags on one page",
                (command, metadata) => ConfigureTagMutation(
                    command, metadata, getOperations, ApiV1OperationCatalog.TagsReplace)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.TagsClear,
                "Clear all tags from one page",
                (command, metadata) => ConfigureTagMutation(
                    command, metadata, getOperations, ApiV1OperationCatalog.TagsClear))
        ];
    }

    private static void ConfigurePageCreate(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var name = new Argument<string>("page-name")
        {
            Description = "Unique page name",
            Arity = ArgumentArity.ExactlyOne
        };
        var bodyStdin = BodyStdinOption();
        var tags = TagLabelOption();
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Arguments.Add(name);
        command.Options.Add(bodyStdin);
        command.Options.Add(tags);
        AddTargetOptions(command, metadata, workspace, notebook);
        command.Validators.Add(result =>
        {
            if (!result.GetValue(bodyStdin))
                result.AddError("--body-stdin is required.");
        });
        command.SetAction((result, cancellationToken) =>
            getOperations().CreatePageAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(name)!,
                result.GetValue(tags) ?? [],
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigurePageUpdate(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var pageId = PageIdOption();
        var revision = ExpectedRevisionOption();
        var bodyStdin = BodyStdinOption();
        var tags = TagPatternOption();
        var untagged = UntaggedOption();
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Options.Add(pageId);
        command.Options.Add(revision);
        command.Options.Add(bodyStdin);
        command.Options.Add(tags);
        command.Options.Add(untagged);
        AddTargetOptions(command, metadata, workspace, notebook);
        AddPageMutationValidator(command, pageId, revision);
        command.Validators.Add(result =>
        {
            if (!result.GetValue(bodyStdin))
                result.AddError("--body-stdin is required.");
        });
        AddTagFilterValidator(command, tags, untagged);
        command.SetAction((result, cancellationToken) =>
            getOperations().UpdatePageAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(pageId),
                result.GetValue(revision),
                result.GetValue(tags) ?? [],
                result.GetValue(untagged),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigurePageGet(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var pageName = OptionalArgument("page-name", "Select by exact page name");
        var pageId = PageIdOption();
        var tags = TagPatternOption();
        var untagged = UntaggedOption();
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Arguments.Add(pageName);
        command.Options.Add(pageId);
        command.Options.Add(tags);
        command.Options.Add(untagged);
        AddTargetOptions(command, metadata, workspace, notebook);
        AddSelectorValidator(command, pageName, pageId);
        AddTagFilterValidator(command, tags, untagged);
        command.SetAction((result, cancellationToken) =>
            getOperations().GetPageAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(pageName),
                result.GetValue(pageId),
                result.GetValue(tags) ?? [],
                result.GetValue(untagged),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigurePageList(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var pattern = OptionalArgument(
            "page-name-pattern",
            "Optional MemoriaNote glob matched against complete page names");
        var sort = StringOption("--sort", "mode", "Sort by name, updated, or created");
        var reverse = BoolOption("--reverse", "Reverse every ordering key");
        var limit = IntOption("--limit", "count", "Return at most this many pages");
        var includeTags = BoolOption(
            "--include-tags",
            "Include canonical tags in each page summary");
        var tags = TagPatternOption();
        var untagged = UntaggedOption();
        var stream = BoolOption("--stream", "Write an NDJSON item stream");
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Arguments.Add(pattern);
        command.Options.Add(sort);
        command.Options.Add(reverse);
        command.Options.Add(limit);
        command.Options.Add(includeTags);
        command.Options.Add(tags);
        command.Options.Add(untagged);
        command.Options.Add(stream);
        AddTargetOptions(command, metadata, workspace, notebook);
        metadata.SetCompletion(
            sort,
            new CliCompletionHint(
                CliCompletionKind.Values,
                "name",
                "updated",
                "created"));
        AddTagFilterValidator(command, tags, untagged);
        command.SetAction((result, cancellationToken) =>
            getOperations().ListPagesAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(pattern),
                result.GetValue(sort),
                result.GetValue(reverse),
                result.GetValue(limit),
                result.GetValue(includeTags),
                result.GetValue(tags) ?? [],
                result.GetValue(untagged),
                result.GetValue(stream),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigurePageFind(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var keywords = new Argument<string[]>("keyword")
        {
            Description = "One or more literal body-search keywords",
            Arity = ArgumentArity.OneOrMore,
            CustomParser = result => result.Tokens.Select(token => token.Value).ToArray()
        };
        var sort = StringOption("--sort", "mode", "Sort by name or updated");
        var limit = IntOption("--limit", "count", "Return at most this many hits");
        var caseSensitive = BoolOption(
            "--case-sensitive",
            "Use ordinal case-sensitive keyword matching");
        var noSnippet = BoolOption("--no-snippet", "Return null snippets");
        var name = StringOption(
            "--name",
            "page-name-pattern",
            "Match a MemoriaNote glob against complete page names");
        var tags = TagPatternOption();
        var untagged = UntaggedOption();
        var stream = BoolOption("--stream", "Write an NDJSON item stream");
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Arguments.Add(keywords);
        command.Options.Add(sort);
        command.Options.Add(limit);
        command.Options.Add(caseSensitive);
        command.Options.Add(noSnippet);
        command.Options.Add(name);
        command.Options.Add(tags);
        command.Options.Add(untagged);
        command.Options.Add(stream);
        AddTargetOptions(command, metadata, workspace, notebook);
        metadata.SetCompletion(
            sort,
            new CliCompletionHint(
                CliCompletionKind.Values,
                "name",
                "updated"));
        AddTagFilterValidator(command, tags, untagged);
        command.SetAction((result, cancellationToken) =>
            getOperations().FindPagesAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(keywords) ?? [],
                result.GetValue(sort),
                result.GetValue(limit),
                result.GetValue(caseSensitive),
                result.GetValue(noSnippet),
                result.GetValue(name),
                result.GetValue(tags) ?? [],
                result.GetValue(untagged),
                result.GetValue(stream),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigurePageRename(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var newName = new Argument<string>("new-name")
        {
            Description = "Resulting unique page name",
            Arity = ArgumentArity.ExactlyOne
        };
        var pageId = PageIdOption();
        var revision = ExpectedRevisionOption();
        var tags = TagPatternOption();
        var untagged = UntaggedOption();
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Arguments.Add(newName);
        command.Options.Add(pageId);
        command.Options.Add(revision);
        command.Options.Add(tags);
        command.Options.Add(untagged);
        AddTargetOptions(command, metadata, workspace, notebook);
        AddPageMutationValidator(command, pageId, revision);
        AddTagFilterValidator(command, tags, untagged);
        command.SetAction((result, cancellationToken) =>
            getOperations().RenamePageAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(pageId),
                result.GetValue(revision),
                result.GetValue(newName)!,
                result.GetValue(tags) ?? [],
                result.GetValue(untagged),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigurePageDelete(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var pageId = PageIdOption();
        var revision = ExpectedRevisionOption();
        var execute = BoolOption("--execute", "Delete the page without prompting");
        var dryRun = BoolOption("--dry-run", "Validate the delete without changing data");
        var tags = TagPatternOption();
        var untagged = UntaggedOption();
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Options.Add(pageId);
        command.Options.Add(revision);
        command.Options.Add(execute);
        command.Options.Add(dryRun);
        command.Options.Add(tags);
        command.Options.Add(untagged);
        AddTargetOptions(command, metadata, workspace, notebook);
        AddPageMutationValidator(command, pageId, revision);
        AddTagFilterValidator(command, tags, untagged);
        command.Validators.Add(result =>
        {
            if (result.GetValue(execute) == result.GetValue(dryRun))
                result.AddError("Specify exactly one of --execute or --dry-run.");
        });
        command.SetAction((result, cancellationToken) =>
            getOperations().DeletePageAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(pageId),
                result.GetValue(revision),
                result.GetValue(dryRun),
                result.GetValue(tags) ?? [],
                result.GetValue(untagged),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureTagList(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var pattern = OptionalArgument(
            "tag-pattern",
            "Optional MemoriaNote glob matched against complete tag labels");
        var limit = IntOption("--limit", "count", "Return at most this many tags");
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Arguments.Add(pattern);
        command.Options.Add(limit);
        AddTargetOptions(command, metadata, workspace, notebook);
        command.SetAction((result, cancellationToken) =>
            getOperations().ListTagsAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(pattern),
                result.GetValue(limit),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureTagGet(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations)
    {
        var pageName = OptionalArgument("page-name", "Select by exact page name");
        var pageId = PageIdOption();
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Arguments.Add(pageName);
        command.Options.Add(pageId);
        AddTargetOptions(command, metadata, workspace, notebook);
        AddSelectorValidator(command, pageName, pageId);
        command.SetAction((result, cancellationToken) =>
            getOperations().GetTagsAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(pageName),
                result.GetValue(pageId),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureTagMutation(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1PageTagOperations> getOperations,
        string operation)
    {
        var pageId = PageIdOption();
        var revision = ExpectedRevisionOption();
        var labels = TagLabelOption();
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Options.Add(pageId);
        command.Options.Add(revision);
        if (operation != ApiV1OperationCatalog.TagsClear)
            command.Options.Add(labels);
        AddTargetOptions(command, metadata, workspace, notebook);
        AddPageMutationValidator(command, pageId, revision);
        if (operation != ApiV1OperationCatalog.TagsClear)
        {
            command.Validators.Add(result =>
            {
                if ((result.GetValue(labels)?.Length ?? 0) == 0)
                    result.AddError("Specify at least one --tag <label> option.");
            });
        }
        command.SetAction((result, cancellationToken) =>
            getOperations().MutateTagsAsync(
                operation,
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(pageId),
                result.GetValue(revision),
                operation == ApiV1OperationCatalog.TagsClear
                    ? []
                    : result.GetValue(labels) ?? [],
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void AddPageMutationValidator(
        Command command,
        Option<string> pageId,
        Option<long?> revision) =>
        command.Validators.Add(result =>
        {
            if (result.GetValue(pageId) is null)
                result.AddError("--id <page-id> is required.");
            if (result.GetValue(revision) is null)
                result.AddError("--expected-revision <revision> is required.");
        });

    private static void AddSelectorValidator(
        Command command,
        Argument<string> pageName,
        Option<string> pageId) =>
        command.Validators.Add(result =>
        {
            if ((result.GetValue(pageName) is null) == (result.GetValue(pageId) is null))
                result.AddError("Specify exactly one of <page-name> or --id <uuid-or-prefix>.");
        });

    private static void AddTagFilterValidator(
        Command command,
        Option<string[]> tags,
        Option<bool> untagged) =>
        command.Validators.Add(result =>
        {
            if ((result.GetValue(tags)?.Length ?? 0) > 0 && result.GetValue(untagged))
                result.AddError("--tag and --untagged cannot be combined.");
        });

    private static void AddTargetOptions(
        Command command,
        CliCommandMetadata metadata,
        Option<string> workspace,
        Option<string> notebook)
    {
        command.Options.Add(workspace);
        command.Options.Add(notebook);
        metadata.SetCompletion(workspace, new CliCompletionHint(CliCompletionKind.ExistingDirectory));
    }

    private static Argument<string> OptionalArgument(string name, string description) =>
        new(name)
        {
            Description = description,
            Arity = ArgumentArity.ZeroOrOne
        };

    private static Option<string> PageIdOption() =>
        StringOption("--id", "uuid-or-prefix", "Select by Page ID or hexadecimal prefix");

    private static Option<string[]> TagPatternOption() =>
        new("--tag")
        {
            Description = "Require a tag-label MemoriaNote glob match; may be repeated",
            HelpName = "tag-pattern",
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false,
            CustomParser = result => result.Tokens.Select(token => token.Value).ToArray()
        };

    private static Option<string[]> TagLabelOption() =>
        new("--tag")
        {
            Description = "Set a literal initial tag label; may be repeated",
            HelpName = "label",
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false,
            CustomParser = result => result.Tokens.Select(token => token.Value).ToArray()
        };

    private static Option<bool> BodyStdinOption() =>
        BoolOption("--body-stdin", "Read the complete page body from standard input");

    private static Option<long?> ExpectedRevisionOption() =>
        new("--expected-revision")
        {
            Description = "Require this positive page revision",
            HelpName = "revision",
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<bool> UntaggedOption() =>
        BoolOption("--untagged", "Match only pages without tags");

    private static Option<string> WorkspaceOption() =>
        StringOption("--workspace", "directory", "Use this directory as the workspace");

    private static Option<string> NotebookOption() =>
        StringOption("--notebook", "notebook", "Use this workspace-root notebook");

    private static Option<string> StringOption(
        string name,
        string helpName,
        string description) =>
        new(name)
        {
            Description = description,
            HelpName = helpName,
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<int?> IntOption(
        string name,
        string helpName,
        string description) =>
        new(name)
        {
            Description = description,
            HelpName = helpName,
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<bool> BoolOption(string name, string description) =>
        new(name)
        {
            Description = description,
            Arity = ArgumentArity.Zero
        };
}
