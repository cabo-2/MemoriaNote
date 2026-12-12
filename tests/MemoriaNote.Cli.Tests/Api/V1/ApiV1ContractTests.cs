using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies the API v1 common contracts and generated JSON metadata.</summary>
[TestFixture]
public sealed class ApiV1ContractTests
{
    /// <summary>Verifies the planned operation inventory is exact and valid.</summary>
    [Test]
    public void OperationCoverage_ContainsTheTwentySixPlannedDottedTokens()
    {
        string[] expected =
        [
            "workspace.status",
            "notebooks.create",
            "notebooks.select",
            "notebooks.list",
            "notebooks.check",
            "notebooks.repair",
            "notebooks.backup",
            "notebooks.restore",
            "notebooks.migrate",
            "notebooks.import",
            "notebooks.export",
            "notebooks.metadata.get",
            "notebooks.metadata.update",
            "pages.create",
            "pages.update",
            "pages.get",
            "pages.list",
            "pages.find",
            "pages.rename",
            "pages.delete",
            "tags.list",
            "tags.get",
            "tags.add",
            "tags.remove",
            "tags.replace",
            "tags.clear"
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ApiV1OperationCatalog.Coverage, Is.EqualTo(expected));
            Assert.That(ApiV1OperationCatalog.Coverage, Is.Unique);
            Assert.That(
                ApiV1OperationCatalog.Coverage.All(ApiV1OperationCatalog.IsValidToken),
                Is.True);
        }
    }

    /// <summary>Verifies operation spelling is restricted to full dotted literals.</summary>
    [TestCase("workspace.status", true)]
    [TestCase("notebooks.metadata.get", true)]
    [TestCase("pages list", false)]
    [TestCase("pages", false)]
    [TestCase("Pages.list", false)]
    [TestCase(".pages.list", false)]
    [TestCase("pages..list", false)]
    [TestCase("pages.list.", false)]
    [TestCase("pages/list", false)]
    public void OperationTokenValidation_EnforcesTheDottedContract(
        string token,
        bool expected)
    {
        Assert.That(ApiV1OperationCatalog.IsValidToken(token), Is.EqualTo(expected));
    }

    /// <summary>Verifies every common error code has one non-success exit mapping.</summary>
    [Test]
    public void ErrorRegistry_MapsEveryCodeUniquely()
    {
        Assert.That(ApiV1ErrorRegistry.Definitions, Has.Count.EqualTo(42));
        foreach (var definition in ApiV1ErrorRegistry.Definitions.Values)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ApiV1ErrorRegistry.Get(definition.Code), Is.SameAs(definition));
                Assert.That(definition.ExitStatus, Is.Not.EqualTo(ApiV1ExitStatus.Success));
                Assert.That(definition.Message, Is.Not.Empty);
            }
        }
    }

    /// <summary>Verifies success uses the compact source-generated envelope contract.</summary>
    [Test]
    public void Serialize_Success_WritesRequiredFieldsAndOmitsError()
    {
        var response = new ApiV1Response<ApiV1EmptyData>(
            ApiV1OperationCatalog.WorkspaceStatus,
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            new ApiV1EmptyData());

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.EmptyDataResponse);

        Assert.That(
            json,
            Is.EqualTo(
                "{\"format\":\"memorianote.cli-api\",\"version\":1," +
                "\"operation\":\"workspace.status\",\"outcome\":\"success\"," +
                "\"exitStatus\":0,\"data\":{},\"warnings\":[]}"));
    }

    /// <summary>Verifies failure includes typed details and a null data field.</summary>
    [Test]
    public void Serialize_Failure_WritesTypedErrorDetails()
    {
        var response = new ApiV1Response<ApiV1EmptyData>(
            ApiV1OperationCatalog.WorkspaceStatus,
            ApiV1Outcome.Failure,
            ApiV1ExitStatus.Validation,
            data: null,
            error: new ApiV1Error(
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(option: "--workspace")));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.EmptyDataResponse);

        Assert.That(
            json,
            Is.EqualTo(
                "{\"format\":\"memorianote.cli-api\",\"version\":1," +
                "\"operation\":\"workspace.status\",\"outcome\":\"failure\"," +
                "\"exitStatus\":2,\"data\":null,\"warnings\":[],\"error\":{" +
                "\"code\":\"request.invalid\",\"message\":\"The request is invalid.\"," +
                "\"details\":{\"option\":\"--workspace\"}}}"));
    }

    /// <summary>Verifies inconsistent outcome, error, and exit combinations are rejected.</summary>
    [Test]
    public void Response_InconsistentClassification_IsRejected()
    {
        Assert.That(
            () => new ApiV1Response<ApiV1EmptyData>(
                ApiV1OperationCatalog.WorkspaceStatus,
                ApiV1Outcome.Success,
                ApiV1ExitStatus.Validation,
                data: null),
            Throws.ArgumentException);
        Assert.That(
            () => new ApiV1Response<ApiV1EmptyData>(
                ApiV1OperationCatalog.WorkspaceStatus,
                ApiV1Outcome.Failure,
                ApiV1ExitStatus.Validation,
                data: null,
                error: new ApiV1Error(
                    ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails())),
            Throws.ArgumentException);
    }

    /// <summary>Verifies stream records use generated metadata and exact record names.</summary>
    [Test]
    public void Serialize_StreamRecords_WritesItemAndTerminalContracts()
    {
        var item = new ApiV1StreamItem<ApiV1EmptyData>(
            ApiV1OperationCatalog.PagesList,
            1,
            new ApiV1EmptyData());
        var terminal = new ApiV1StreamResult(
            ApiV1OperationCatalog.PagesList,
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            emittedCount: 1,
            hasMore: false);

        var itemJson = JsonSerializer.Serialize(
            item,
            ApiV1JsonSerializerContext.Default.EmptyDataStreamItem);
        var terminalJson = JsonSerializer.Serialize(
            terminal,
            ApiV1JsonSerializerContext.Default.ApiV1StreamResult);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(itemJson, Does.Contain("\"record\":\"item\",\"sequence\":1"));
            Assert.That(terminalJson, Does.Contain("\"record\":\"result\""));
            Assert.That(terminalJson, Does.Contain("\"emittedCount\":1"));
            Assert.That(terminalJson, Does.Not.Contain("\"error\""));
        }
    }
}
