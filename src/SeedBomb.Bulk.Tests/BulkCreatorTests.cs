using Microsoft.Crm.Sdk.Messages;
using Microsoft.Extensions.Logging;
using SeedBomb.Core.EdgeCases;
using SeedBomb.Core.Generators;
using SeedBomb.Core.Graph;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using System.ServiceModel;

namespace SeedBomb.Bulk.Tests;

public class BulkCreatorTests
{
    // Helper: build a BulkCreator with real collaborators and a mocked service.
    // ServiceClient.RecommendedDegreesOfParallelism is not mockable; this stands in for the server's hint.
    private sealed class HintedBulkCreator(
        Func<int> hint,
        IOrganizationServiceAsync2 service,
        GeneratorFactory generatorFactory,
        EdgeCaseValidator edgeCaseValidator,
        MessageAvailabilityChecker messageChecker,
        ThrottlePolicy throttlePolicy,
        TopologicalSort topologicalSort,
        DeferredLookupBackfill deferredBackfill,
        ILogger<BulkCreator> logger)
        : BulkCreator(service, generatorFactory, edgeCaseValidator, messageChecker, throttlePolicy,
            topologicalSort, deferredBackfill, logger)
    {
        protected override int RecommendedDopHint => hint();
    }

    private static (BulkCreator sut, Mock<IOrganizationServiceAsync2> serviceMock) BuildSut(
        ILogger<BulkCreator>? logger = null, Func<int>? dopHint = null)
    {
        var serviceMock = new Mock<IOrganizationServiceAsync2>();

        // RetrieveMultipleAsync serves only the UpdateMultiple probe (DeferredLookupBackfill);
        // CreateMultiple availability is no longer probed.
        serviceMock
            .Setup(s => s.RetrieveMultipleAsync(It.IsAny<QueryBase>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntityCollection());

        var generatorFactory = new GeneratorFactory(NullLogger<GeneratorFactory>.Instance);
        var edgeCaseValidator = new EdgeCaseValidator(NullLogger<EdgeCaseValidator>.Instance);
        var messageChecker = new MessageAvailabilityChecker(
            serviceMock.Object,
            NullLogger<MessageAvailabilityChecker>.Instance);
        var throttlePolicy = new ThrottlePolicy(NullLogger<ThrottlePolicy>.Instance);
        var topologicalSort = new TopologicalSort(NullLogger<TopologicalSort>.Instance);
        var deferredBackfill = new DeferredLookupBackfill(
            serviceMock.Object,
            messageChecker,
            new ThrottlePolicy(NullLogger<ThrottlePolicy>.Instance),
            NullLogger<DeferredLookupBackfill>.Instance);

        var sut = dopHint is null
            ? new BulkCreator(
                serviceMock.Object,
                generatorFactory,
                edgeCaseValidator,
                messageChecker,
                throttlePolicy,
                topologicalSort,
                deferredBackfill,
                logger ?? NullLogger<BulkCreator>.Instance)
            : new HintedBulkCreator(
                dopHint,
                serviceMock.Object,
                generatorFactory,
                edgeCaseValidator,
                messageChecker,
                throttlePolicy,
                topologicalSort,
                deferredBackfill,
                logger ?? NullLogger<BulkCreator>.Instance);

        return (sut, serviceMock);
    }

    private static Task<GenerationResult> RunAccountsThenContactsAsync(BulkCreator sut, int? maxParallelism = null)
    {
        var graph = new DependencyGraph();
        graph.AddNode("account");
        graph.AddNode("contact");
        return sut.CreateAsync(
            new GenerationConfig
            {
                EntityLogicalNames = ["account", "contact"],
                RecordCounts = new Dictionary<string, int> { ["account"] = 2, ["contact"] = 2 },
                BatchSize = 1,
                MaxParallelism = maxParallelism,
            },
            new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
            {
                ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 100 }),
                ["contact"] = Meta("contact", new StringAttributeMetadata { LogicalName = "lastname", MaxLength = 100 }),
            },
            graph);
    }

    private static IEnumerable<string> BatchDops(RecordingLogger<BulkCreator> logger) =>
        logger.Lines
            .Where(l => l.StartsWith("[timing] batch ", StringComparison.Ordinal))
            .Select(l => l[(l.IndexOf(", DOP ", StringComparison.Ordinal) + 6)..].Split(',')[0]);

    [Fact]
    public async Task Dop_ServerHint_IsUsedFromTheFirstTable()
    {
        // The hint used to be adopted only after table 0, so the first table always ran at 8.
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger, dopHint: () => 4);
        AnswerCreates(serviceMock);

        await RunAccountsThenContactsAsync(sut);

        Assert.Equal(["4", "4", "4", "4"], BatchDops(logger));
    }

    [Fact]
    public async Task Dop_ExplicitConfigBelowTheHint_IsUsed()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger, dopHint: () => 4);
        AnswerCreates(serviceMock);

        var result = await RunAccountsThenContactsAsync(sut, maxParallelism: 2);

        Assert.All(BatchDops(logger), dop => Assert.Equal("2", dop));
        Assert.Empty(result.Notices);
    }

    [Fact]
    public async Task Dop_ExplicitConfigAboveTheHint_IsCappedAtTheHintAndReported()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger, dopHint: () => 4);
        AnswerCreates(serviceMock);

        var result = await RunAccountsThenContactsAsync(sut, maxParallelism: 8);

        Assert.All(BatchDops(logger), dop => Assert.Equal("4", dop));
        // Two tables hit the same cap: one notice, not two.
        var notice = Assert.Single(result.Notices);
        Assert.Contains("capped at 4", notice, StringComparison.Ordinal);
        Assert.Contains("8 was requested", notice, StringComparison.Ordinal);
        Assert.Contains(logger.Lines, l => l.Contains("above the server hint", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Dop_ExplicitConfigEqualToTheHint_IsNotReported()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger, dopHint: () => 4);
        AnswerCreates(serviceMock);

        var result = await RunAccountsThenContactsAsync(sut, maxParallelism: 4);

        Assert.All(BatchDops(logger), dop => Assert.Equal("4", dop));
        Assert.Empty(result.Notices);
    }

    [Fact]
    public async Task Dop_ExplicitConfigWithNoHint_IsUsedAsConfigured()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger, dopHint: () => 0);
        AnswerCreates(serviceMock);

        var result = await RunAccountsThenContactsAsync(sut, maxParallelism: 8);

        Assert.All(BatchDops(logger), dop => Assert.Equal("8", dop));
        Assert.Empty(result.Notices);
    }

    [Fact]
    public async Task Dop_NoHint_FallsBackToEight()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger, dopHint: () => 0);
        AnswerCreates(serviceMock);

        await RunAccountsThenContactsAsync(sut);

        Assert.All(BatchDops(logger), dop => Assert.Equal("8", dop));
    }

    [Fact]
    public async Task Dop_HintAboveMaxDop_IsUsedUnclampedAndLogged()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger, dopHint: () => GenerationLimits.MaxDop + 4);
        AnswerCreates(serviceMock);

        await RunAccountsThenContactsAsync(sut);

        Assert.All(BatchDops(logger), dop => Assert.Equal((GenerationLimits.MaxDop + 4).ToString(), dop));
        Assert.Contains(logger.Lines, l => l.Contains("above the configurable maximum", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Dop_HintThatChangesBetweenTables_IsReadPerTable()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var reads = 0;
        // The warmup log reads once, then each table reads once: account sees 4, contact sees 6.
        var (sut, serviceMock) = BuildSut(logger, dopHint: () => ++reads <= 2 ? 4 : 6);
        AnswerCreates(serviceMock);

        await RunAccountsThenContactsAsync(sut);

        Assert.Equal(["4", "4", "6", "6"], BatchDops(logger)
            .Zip(logger.Lines.Where(l => l.StartsWith("[timing] batch ", StringComparison.Ordinal)))
            .OrderBy(p => p.Second.StartsWith("[timing] batch contact", StringComparison.Ordinal))
            .Select(p => p.First));
    }

    [Fact]
    public async Task Warmup_RunsBeforeTheFirstTable_WheneverDopIsAutomatic()
    {
        // Previously gated on 5,000+ total rows, so small runs never saw the hint before writing.
        var (sut, serviceMock) = BuildSut(dopHint: () => 4);
        AnswerCreates(serviceMock);

        await RunAccountsThenContactsAsync(sut);

        serviceMock.Verify(s => s.ExecuteAsync(It.IsAny<WhoAmIRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Warmup_IsSkipped_WhenDopIsConfigured()
    {
        var (sut, serviceMock) = BuildSut(dopHint: () => 4);
        AnswerCreates(serviceMock);

        await RunAccountsThenContactsAsync(sut, maxParallelism: 2);

        serviceMock.Verify(s => s.ExecuteAsync(It.IsAny<WhoAmIRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_EmptyConfig_ReturnsEmptyResult()
    {
        var (sut, _) = BuildSut();

        var config = new GenerationConfig
        {
            EntityLogicalNames = [],
            RecordCounts = new Dictionary<string, int>()
        };

        var graph = new DependencyGraph();
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase);

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.NotNull(result);
        Assert.Empty(result.CreatedRecords);
        Assert.Empty(result.Errors);
        Assert.Equal(0, result.TotalRecords);
    }

    [Fact]
    public async Task CreateAsync_EntityWithZeroRecordCount_SkipsEntity()
    {
        var (sut, _) = BuildSut();

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 0 }
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.NotNull(result);
        Assert.Empty(result.CreatedRecords);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task CreateAsync_EntityMissingFromMetadata_SkipsWithoutError()
    {
        var (sut, _) = BuildSut();

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 5 }
        };

        // Empty metadata -- entity won't be found
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase);

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.NotNull(result);
        Assert.Empty(result.CreatedRecords);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task CreateAsync_CancellationHonoured_ThrowsOperationCancelled()
    {
        var (sut, _) = BuildSut();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 }
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CreateAsync(config, metadata, graph, ct: cts.Token));
    }

    [Fact]
    public async Task CreateAsync_NullConfig_ThrowsArgumentNullException()
    {
        var (sut, _) = BuildSut();

        var graph = new DependencyGraph();
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            sut.CreateAsync(null!, metadata, graph));
    }

    [Fact]
    public async Task CreateAsync_NullMetadata_ThrowsArgumentNullException()
    {
        var (sut, _) = BuildSut();

        var config = new GenerationConfig
        {
            EntityLogicalNames = [],
            RecordCounts = new Dictionary<string, int>()
        };

        var graph = new DependencyGraph();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            sut.CreateAsync(config, null!, graph));
    }

    [Fact]
    public async Task CreateAsync_NullGraph_ThrowsArgumentNullException()
    {
        var (sut, _) = BuildSut();

        var config = new GenerationConfig
        {
            EntityLogicalNames = [],
            RecordCounts = new Dictionary<string, int>()
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            sut.CreateAsync(config, metadata, null!));
    }

    [Fact]
    public void Constructor_NullService_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new BulkCreator(
            null!,
            new GeneratorFactory(NullLogger<GeneratorFactory>.Instance),
            new EdgeCaseValidator(NullLogger<EdgeCaseValidator>.Instance),
            new MessageAvailabilityChecker(new Mock<IOrganizationServiceAsync2>().Object, NullLogger<MessageAvailabilityChecker>.Instance),
            new ThrottlePolicy(NullLogger<ThrottlePolicy>.Instance),
            new TopologicalSort(NullLogger<TopologicalSort>.Instance),
            new DeferredLookupBackfill(
                new Mock<IOrganizationServiceAsync2>().Object,
                new MessageAvailabilityChecker(new Mock<IOrganizationServiceAsync2>().Object, NullLogger<MessageAvailabilityChecker>.Instance),
                new ThrottlePolicy(NullLogger<ThrottlePolicy>.Instance),
                NullLogger<DeferredLookupBackfill>.Instance),
            NullLogger<BulkCreator>.Instance));
    }

    [Fact]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var serviceMock = new Mock<IOrganizationServiceAsync2>();

        Assert.Throws<ArgumentNullException>(() => new BulkCreator(
            serviceMock.Object,
            new GeneratorFactory(NullLogger<GeneratorFactory>.Instance),
            new EdgeCaseValidator(NullLogger<EdgeCaseValidator>.Instance),
            new MessageAvailabilityChecker(serviceMock.Object, NullLogger<MessageAvailabilityChecker>.Instance),
            new ThrottlePolicy(NullLogger<ThrottlePolicy>.Instance),
            new TopologicalSort(NullLogger<TopologicalSort>.Instance),
            new DeferredLookupBackfill(
                serviceMock.Object,
                new MessageAvailabilityChecker(serviceMock.Object, NullLogger<MessageAvailabilityChecker>.Instance),
                new ThrottlePolicy(NullLogger<ThrottlePolicy>.Instance),
                NullLogger<DeferredLookupBackfill>.Instance),
            null!));
    }

    [Fact]
    public async Task CreateAsync_OwnerIdSystemRequired_OmitsFromPayloadAndDoesNotThrow()
    {
        var (sut, serviceMock) = BuildSut();

        var capturedEntities = new List<Entity>();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<OrganizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrganizationRequest req, CancellationToken _) =>
            {
                if (req is CreateMultipleRequest)
                {
                    // Runtime rejection (as for OOB tables like account): BulkCreator must catch
                    // this, mark the entity, and fall back to ExecuteMultiple.
                    throw new FaultException<OrganizationServiceFault>(
                        new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040800) });
                }

                if (req is ExecuteMultipleRequest emr)
                {
                    var responses = new ExecuteMultipleResponseItemCollection();
                    for (int i = 0; i < emr.Requests.Count; i++)
                    {
                        if (emr.Requests[i] is CreateRequest cr)
                            capturedEntities.Add(cr.Target);
                        var createResp = new CreateResponse { Results = { ["id"] = Guid.NewGuid() } };
                        responses.Add(new ExecuteMultipleResponseItem { RequestIndex = i, Response = createResp });
                    }
                    return new ExecuteMultipleResponse { Results = { ["Responses"] = responses } };
                }
                return new OrganizationResponse();
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var ownerLookup = new LookupAttributeMetadata
        {
            LogicalName = "ownerid",
            Targets = ["systemuser", "team"]
        };
        ownerLookup.GetType().GetProperty("RequiredLevel")!.SetValue(
            ownerLookup,
            new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.SystemRequired));

        var meta = new EntityMetadata { LogicalName = "account" };
        meta.GetType().GetProperty("Attributes")!.SetValue(meta, new AttributeMetadata[] { ownerLookup });

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1 },
            BatchSize = 10
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = meta
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.NotNull(result);
        Assert.Empty(result.Errors);
        Assert.Single(capturedEntities);
        Assert.False(capturedEntities[0].Contains("ownerid"),
            "ownerid must be omitted so Dataverse defaults to the calling user");
    }

    [Fact]
    public async Task CreateAsync_NonOwnerIdSystemRequiredLookupWithoutGenerator_StillThrows()
    {
        var (sut, _) = BuildSut();

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var customLookup = new LookupAttributeMetadata
        {
            LogicalName = "new_customrequiredlookupid",
            Targets = ["contact"]
        };
        customLookup.GetType().GetProperty("RequiredLevel")!.SetValue(
            customLookup,
            new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.SystemRequired));

        var meta = new EntityMetadata { LogicalName = "account" };
        meta.GetType().GetProperty("Attributes")!.SetValue(meta, new AttributeMetadata[] { customLookup });

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1 },
            BatchSize = 10
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = meta
        };

        var ex = await Assert.ThrowsAsync<DataGenerationException>(() =>
            sut.CreateAsync(config, metadata, graph));
        Assert.Contains("SystemRequired", ex.Message);
        Assert.Contains("new_customrequiredlookupid", ex.Message);
    }

    [Fact]
    public async Task CreateAsync_EmptyConfig_ReturnsNonNegativeElapsedTime()
    {
        var (sut, _) = BuildSut();

        var config = new GenerationConfig
        {
            EntityLogicalNames = [],
            RecordCounts = new Dictionary<string, int>()
        };

        var graph = new DependencyGraph();
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase);

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.True(result.Elapsed >= TimeSpan.Zero);
    }

    [Fact]
    public async Task CreateAsync_WholeBatchFails_ReportsEveryLostRow()
    {
        // CreateMultiple is transactional: one rejected request loses the whole batch.
        var (sut, serviceMock) = BuildSut();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<OrganizationRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ProtocolException("The remote server returned an unexpected response: (429)  ."));

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 0,
            MaxParallelism = 1,
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(0, result.TotalRecords);
        var error = Assert.Single(result.Errors);
        Assert.Equal(10, error.RowCount);
    }

    [Fact]
    public async Task CreateAsync_WholeBatchFault_KeepsTheDataverseFaultCode()
    {
        // CR-001: RejectionClassifier reads FaultCode to tell service-protection throttling apart.
        var (sut, serviceMock) = BuildSut();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<OrganizationRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new FaultException<OrganizationServiceFault>(new OrganizationServiceFault
            {
                ErrorCode = -2147015902,
                Message = "Number of requests exceeded the limit of 6000 over time window of 300 seconds.",
            }));

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 0,
            MaxParallelism = 1,
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        var error = Assert.Single(result.Errors);
        Assert.Equal(-2147015902, error.FaultCode);
        Assert.True(error.IsTransient);   // was Assert.False: a throttle fault is now the policy's to retry
    }

    [Fact]
    public async Task CreateAsync_DataFaultOnCreateMultiple_RecordsOneBatchErrorAndNeverFallsBack()
    {
        // Recommendation 2: a data fault (plug-in, required field, duplicate key) on a transactional
        // CreateMultiple is terminal for the batch. Replaying it as 10 Creates spends budget on
        // requests known to fail and floods the sheet with identical lines.
        var (sut, serviceMock) = BuildSut();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<CreateMultipleRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new FaultException<OrganizationServiceFault>(new OrganizationServiceFault
            {
                ErrorCode = -2147220969,
                Message = "Attribute validation error",
            }));

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 0,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        var error = Assert.Single(result.Errors);
        Assert.Equal(-2147220969, error.FaultCode);
        Assert.Equal(10, error.RowCount);
        Assert.Equal(Enumerable.Range(0, 10), error.RowIndexes);
        serviceMock.Verify(s => s.ExecuteAsync(It.IsAny<ExecuteMultipleRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_UnreachableEndpoint_MarksTheBatchTransient()
    {
        // A dropped network surfaces as EndpointNotFoundException; Retry must be offered for it.
        var (sut, serviceMock) = BuildSut();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<OrganizationRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EndpointNotFoundException(
                "There was no endpoint listening at https://contoso.crm.dynamics.com."));

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 0,
            MaxParallelism = 1,
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        var error = Assert.Single(result.Errors);
        Assert.True(error.IsTransient);
        Assert.Equal(10, error.RowCount);
    }

    [Fact]
    public async Task CreateAsync_CancelledMidEntity_ReturnsRowsAlreadyWritten()
    {
        // WR-002: cancel does not roll back, so the rows already written must come back with their IDs.
        var (sut, serviceMock) = BuildSut();
        using var cts = new CancellationTokenSource();
        var calls = 0;
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<OrganizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrganizationRequest req, CancellationToken token) =>
            {
                if (++calls > 1)
                {
                    cts.Cancel();
                    token.ThrowIfCancellationRequested();
                }

                var cmr = (CreateMultipleRequest)req;
                return new CreateMultipleResponse { Results = { ["Ids"] = cmr.Targets.Entities.Select(e => Guid.NewGuid()).ToArray() } };
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");

        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 20 },
            BatchSize = 10,
            MaxParallelism = 1,
        };

        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph, ct: cts.Token);

        Assert.True(result.Cancelled);
        Assert.Equal(10, result.CreatedRecords["account"].Count);
    }

    [Fact]
    public async Task CreateAsync_BatchSizeAboveExecuteMultipleCap_ThrowsBeforeAnyRequest()
    {
        var (sut, serviceMock) = BuildSut();
        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1 },
            BatchSize = 1001,
        };

        await Assert.ThrowsAsync<DataGenerationException>(() =>
            sut.CreateAsync(config, new Dictionary<string, EntityMetadata>(), graph));
        serviceMock.Verify(
            s => s.ExecuteAsync(It.IsAny<OrganizationRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static EntityMetadata Meta(string name, params AttributeMetadata[] attrs)
    {
        var meta = new EntityMetadata { LogicalName = name };
        meta.GetType().GetProperty("Attributes")!.SetValue(meta, attrs);
        // Real metadata always carries it; PreparedLookupRun reads in-run lookup targets through it.
        meta.GetType().GetProperty(nameof(EntityMetadata.PrimaryIdAttribute))!.SetValue(meta, name + "id");
        return meta;
    }

    private static LookupAttributeMetadata RequiredLookup(string name, string target)
    {
        var attr = new LookupAttributeMetadata { LogicalName = name, Targets = [target] };
        attr.GetType().GetProperty("RequiredLevel")!.SetValue(
            attr, new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.SystemRequired));
        return attr;
    }

    [Fact]
    public async Task CreateAsync_RequiredLookupGapOnSecondTable_WritesNothing()
    {
        // CR-003: the check ran inside the write loop, after the first table was committed.
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);
        var graph = new DependencyGraph();
        graph.AddNode("account");
        graph.AddNode("contact");
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 50 }),
            // Points outside the run: no table in this run creates new_external, so only a rule can supply it.
            ["contact"] = Meta("contact", RequiredLookup("new_requiredid", "new_external")),
        };
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account", "contact"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1, ["contact"] = 1 },
            BatchSize = 10,
        };

        var ex = await Assert.ThrowsAsync<DataGenerationException>(() => sut.CreateAsync(config, metadata, graph));

        Assert.Contains("new_requiredid", ex.Message, StringComparison.Ordinal);
        serviceMock.Verify(s => s.ExecuteAsync(
            It.Is<OrganizationRequest>(r => r is CreateMultipleRequest || r is ExecuteMultipleRequest),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_RequiredLookupToTableCreatedEarlier_NeedsNoRule()
    {
        // CR-003 amendment: the run creates account before contact, so the lookup is filled from the in-run pool.
        var (sut, serviceMock) = BuildSut();
        var captured = AnswerCreates(serviceMock);
        var graph = new DependencyGraph();
        graph.AddEdge("contact", "account");
        var lookup = RequiredLookup("new_requiredid", "account");
        lookup.IsValidForCreate = true; // FieldFilter only generates creatable columns
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 50 }),
            ["contact"] = Meta("contact", lookup),
        };
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account", "contact"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1, ["contact"] = 1 },
            BatchSize = 10,
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Single(result.CreatedRecords["account"]);
        Assert.Single(result.CreatedRecords["contact"]);
        var contact = Assert.Single(captured, e => e.LogicalName == "contact");
        var reference = Assert.IsType<EntityReference>(contact["new_requiredid"]);
        Assert.Equal("account", reference.LogicalName);
        Assert.Contains(reference.Id, result.CreatedRecords["account"]);
    }

    // Serves `accounts` as the environment's existing account rows (PreparedLookupRun reads them).
    private static void ExistingAccounts(Mock<IOrganizationServiceAsync2> serviceMock, List<Guid> accounts) =>
        serviceMock
            .Setup(s => s.RetrieveMultipleAsync(
                It.Is<QueryBase>(q => q is QueryExpression && ((QueryExpression)q).EntityName == "account"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new EntityCollection(accounts.Select(id => new Entity("account", id)).ToList()));

    private static (Dictionary<string, EntityMetadata> Metadata, DependencyGraph Graph) AccountContact()
    {
        var graph = new DependencyGraph();
        graph.AddEdge("contact", "account");
        var lookup = RequiredLookup("new_requiredid", "account");
        lookup.IsValidForCreate = true;
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 50 }),
            ["contact"] = Meta("contact", lookup,
                new StringAttributeMetadata { LogicalName = "lastname", MaxLength = 50, IsValidForCreate = true }),
        };
        return (metadata, graph);
    }

    [Fact]
    public async Task CreateAsync_ImplicitRequiredLookup_PrefersThisRunsParents()
    {
        // WR-002: an existing account must not win over the account this run created.
        var (sut, serviceMock) = BuildSut();
        var captured = AnswerCreates(serviceMock);
        ExistingAccounts(serviceMock, [Guid.Parse("11111111-1111-1111-1111-111111111111")]);
        var (metadata, graph) = AccountContact();
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account", "contact"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1, ["contact"] = 1 },
            BatchSize = 10,
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        var contact = Assert.Single(captured, e => e.LogicalName == "contact");
        Assert.Contains(((EntityReference)contact["new_requiredid"]).Id, result.CreatedRecords["account"]);
    }

    [Fact]
    public async Task CreateAsync_ImplicitRequiredLookupWithInRunParent_ReadsNothingFromTheEnvironment()
    {
        // Recommendation 5: the implicit rule prefers this run's parents, so the pre-run
        // RetrieveMultiple over the parent table is wasted budget and an unlabelled stall.
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);
        var (metadata, graph) = AccountContact();
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account", "contact"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 2, ["contact"] = 2 },
            BatchSize = 10,
            MaxParallelism = 1,
        };
        var phases = new List<string>();
        var progress = new InlineProgress(p => phases.Add(p.Phase));

        var result = await sut.CreateAsync(config, metadata, graph, progress);

        Assert.Equal(4, result.TotalRecords);
        serviceMock.Verify(s => s.RetrieveMultipleAsync(
            It.Is<QueryBase>(q => q is QueryExpression && ((QueryExpression)q).EntityName == "account"),
            It.IsAny<CancellationToken>()), Times.Never);
        Assert.Contains("Preparing lookups", phases);
    }

    [Fact]
    public async Task CreateAsync_ImplicitRequiredLookupWithFailedInRunParent_FallsBackToEnvironment()
    {
        var existing = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var (sut, serviceMock) = BuildSut();
        var captured = AnswerCreates(serviceMock, e => e.LogicalName == "account");
        ExistingAccounts(serviceMock, [existing]);
        var (metadata, graph) = AccountContact();
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account", "contact"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1, ["contact"] = 1 },
            BatchSize = 10,
            MaxRetries = 0,
            MaxParallelism = 1,
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Empty(result.CreatedRecords.GetValueOrDefault("account", []));
        var contact = Assert.Single(captured, e => e.LogicalName == "contact");
        Assert.Equal(existing, Assert.IsType<EntityReference>(contact["new_requiredid"]).Id);
        serviceMock.Verify(s => s.RetrieveMultipleAsync(
            It.Is<QueryBase>(q => q is QueryExpression && ((QueryExpression)q).EntityName == "account"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ChildOnlyRetry_KeepsTopologyAndRegeneratesTheRow()
    {
        // WR-001: retrying only contact row 1 keeps account in the topology (empty filter), passes
        // required-lookup preflight, writes no account, and regenerates the row's original values.
        var (sut, serviceMock) = BuildSut();
        var captured = AnswerCreates(serviceMock);
        var existing = new List<Guid>();
        ExistingAccounts(serviceMock, existing);
        var (metadata, graph) = AccountContact();
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account", "contact"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1, ["contact"] = 2 },
            BatchSize = 10,
            Seed = 42,
        };
        var first = await sut.CreateAsync(config, metadata, graph);
        var original = captured.Where(e => e.LogicalName == "contact").ToList();
        existing.AddRange(first.CreatedRecords["account"]);
        captured.Clear();

        var retry = config with
        {
            RowIndexes = new Dictionary<string, IReadOnlyList<int>>(StringComparer.OrdinalIgnoreCase)
            {
                ["contact"] = [1],
                ["account"] = [],
            },
        };
        await sut.CreateAsync(retry, metadata, graph);

        var row = Assert.Single(captured);
        Assert.Equal("contact", row.LogicalName);
        Assert.Equal(original[1]["lastname"], row["lastname"]);
        Assert.Equal(first.CreatedRecords["account"].Single(), ((EntityReference)row["new_requiredid"]).Id);
    }

    [Fact]
    public async Task CreateAsync_RequiredLookupToTableCreatedEarly_KeepsAnExplicitRule()
    {
        // The implicit lookupRandom rule must never replace a user's rule on the same column.
        var external = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var (sut, serviceMock) = BuildSut();
        var captured = AnswerCreates(serviceMock);
        var graph = new DependencyGraph();
        graph.AddEdge("contact", "account");
        var lookup = RequiredLookup("new_requiredid", "account");
        lookup.IsValidForCreate = true;
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 50 }),
            ["contact"] = Meta("contact", lookup),
        };
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account", "contact"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1, ["contact"] = 1 },
            BatchSize = 10,
            FieldRules = new Dictionary<string, Dictionary<string, SeedBomb.Core.Rules.FieldRule>>
            {
                ["contact"] = new()
                {
                    ["new_requiredid"] = new SeedBomb.Core.Rules.ConstantRule(System.Text.Json.JsonDocument.Parse(
                        $$"""{"entity":"account","id":"{{external}}"}""").RootElement),
                },
            },
        };

        await sut.CreateAsync(config, metadata, graph);

        var contact = Assert.Single(captured, e => e.LogicalName == "contact");
        Assert.Equal(external, Assert.IsType<EntityReference>(contact["new_requiredid"]).Id);
    }

    [Fact]
    public async Task CreateAsync_FailureAfterAWrite_ReturnsWrittenIds()
    {
        // CR-003: any non-cancel exception after a table committed discarded allCreatedRecords.
        // The opening "Linking" snapshot (BulkCreator.cs:156) is reported after the last table commits.
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);
        var graph = new DependencyGraph();
        graph.AddNode("account");
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 50 }),
        };
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 2 },
            BatchSize = 10,
        };

        var result = await sut.CreateAsync(config, metadata, graph, new InlineProgress(p =>
        {
            if (p.Phase == "Linking") throw new InvalidOperationException("link phase exploded");
        }));

        Assert.Equal(2, result.TotalRecords);
        Assert.False(result.Cancelled);
        Assert.Contains("link phase exploded", result.FatalError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_FailureAfterBatchWrite_ReturnsCurrentTableIds()
    {
        // CR-003: a mid-table failure must drain successful batch IDs before leaving the helper.
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);
        var graph = new DependencyGraph();
        graph.AddNode("account");
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 50 }),
        };
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 4 },
            BatchSize = 2,
            MaxParallelism = 1,
        };

        var result = await sut.CreateAsync(config, metadata, graph, new InlineProgress(p =>
        {
            if (p.Phase == "Generating") throw new InvalidOperationException("create progress exploded");
        }));

        Assert.Equal(2, result.TotalRecords);
        Assert.Equal(2, result.CreatedRecords["account"].Count);
        Assert.False(result.Cancelled);
        Assert.Equal("create progress exploded", result.FatalError);
    }

    // Progress<T> posts to the thread pool; this reports inline so a throw lands inside CreateAsync.
    private sealed class InlineProgress(Action<SeedBomb.Bulk.Contracts.BulkCreationProgress> report)
        : IProgress<SeedBomb.Bulk.Contracts.BulkCreationProgress>
    {
        public void Report(SeedBomb.Bulk.Contracts.BulkCreationProgress value) => report(value);
    }

    // CreateMultiple → "unsupported" fault, so every create goes through ExecuteMultiple. Each
    // CreateRequest gets a new id unless reject(target) is true, which returns a throttle fault.
    private static List<Entity> AnswerCreates(
        Mock<IOrganizationServiceAsync2> serviceMock, Func<Entity, bool>? reject = null)
    {
        var captured = new List<Entity>();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<OrganizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrganizationRequest req, CancellationToken _) =>
            {
                if (req is CreateMultipleRequest)
                    throw new FaultException<OrganizationServiceFault>(
                        new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040800) });
                if (req is not ExecuteMultipleRequest emr)
                    return new OrganizationResponse();

                var responses = new ExecuteMultipleResponseItemCollection();
                for (int i = 0; i < emr.Requests.Count; i++)
                {
                    if (emr.Requests[i] is not CreateRequest cr)
                    {
                        responses.Add(new ExecuteMultipleResponseItem { RequestIndex = i, Response = new OrganizationResponse() });
                        continue;
                    }

                    lock (captured) captured.Add(cr.Target);
                    responses.Add(reject?.Invoke(cr.Target) == true
                        ? new ExecuteMultipleResponseItem
                        {
                            RequestIndex = i,
                            Fault = new OrganizationServiceFault { ErrorCode = -2147015902, Message = "request throttled" },
                        }
                        : new ExecuteMultipleResponseItem
                        {
                            RequestIndex = i,
                            Response = new CreateResponse { Results = { ["id"] = Guid.NewGuid() } },
                        });
                }

                return new ExecuteMultipleResponse { Results = { ["Responses"] = responses } };
            });
        return captured;
    }

    [Fact]
    public async Task CreateAsync_ClientTimeoutOnUnkeyedTable_ReportsUnknownOutcomeWithoutResending()
    {
        var (sut, serviceMock) = BuildSut();
        var sends = 0;
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<CreateMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((_, _) =>
            {
                sends++;
                throw new TaskCanceledException("HttpClient.Timeout elapsed");
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 3,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(1, sends);
        var error = Assert.Single(result.Errors);
        Assert.True(error.OutcomeUnknown);
        Assert.False(error.IsTransient);
        Assert.Equal(10, error.RowCount);
        Assert.Contains("outcome unknown", error.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateAsync_AmbiguousCreateMultipleTransportFailure_IsUnknownWithoutResend()
    {
        var (sut, serviceMock) = BuildSut();
        var sends = 0;
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<CreateMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((_, _) =>
            {
                sends++;
                throw new HttpRequestException("connection reset after upload");
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 3,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(1, sends);
        var error = Assert.Single(result.Errors);
        Assert.True(error.OutcomeUnknown);
        Assert.False(error.IsTransient);
        Assert.Equal(10, error.RowCount);
    }

    [Fact]
    public async Task CreateAsync_AmbiguousCreateMultipleTransportFailure_SplitsKeyedBatch()
    {
        var (sut, serviceMock) = BuildSut();
        var sizes = new List<int>();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<CreateMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((req, _) =>
            {
                var count = ((CreateMultipleRequest)req).Targets.Entities.Count;
                sizes.Add(count);
                if (count == 10)
                    throw new CommunicationException("connection reset", new HttpRequestException("reset"));
                return Task.FromResult<OrganizationResponse>(new CreateMultipleResponse
                {
                    Results = { ["Ids"] = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray() }
                });
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = KeyedConfig("scope") with
        {
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 3,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = KeyedAccount(),
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal([10, 5, 5], sizes);
        Assert.Equal(10, result.TotalRecords);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task CreateAsync_ClientTimeoutOnUnkeyedBatch_HalvesTheNextBatchSize()
    {
        var (sut, serviceMock) = BuildSut();
        var sizes = new List<int>();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<CreateMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((req, _) =>
            {
                var count = ((CreateMultipleRequest)req).Targets.Entities.Count;
                sizes.Add(count);
                if (sizes.Count == 1) throw new TaskCanceledException("HttpClient.Timeout elapsed");
                return Task.FromResult<OrganizationResponse>(new CreateMultipleResponse
                {
                    Results = { ["Ids"] = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray() }
                });
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1000 },
            BatchSize = 500,
            MaxRetries = 0,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(1000, sizes.Sum());
        Assert.Equal(500, sizes[0]);
        Assert.Equal(250, sizes[1]);
        Assert.Equal(500, Assert.Single(result.Errors).RowCount);
    }

    [Fact]
    public async Task CreateAsync_ClientTimeoutOnKeyedTable_SplitsTheBatchOnce()
    {
        // A table with an alternate key makes a duplicate resend fail as a duplicate key rather than
        // write twice, so the halves can be resent. Sizes seen: 10 (timeout), then 5 and 5.
        var (sut, serviceMock) = BuildSut();
        var sizes = new List<int>();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<CreateMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((req, _) =>
            {
                var count = ((CreateMultipleRequest)req).Targets.Entities.Count;
                sizes.Add(count);
                if (count == 10) throw new TaskCanceledException("HttpClient.Timeout elapsed");
                return Task.FromResult<OrganizationResponse>(new CreateMultipleResponse
                {
                    Results = { ["Ids"] = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray() }
                });
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = KeyedConfig("scope") with
        {
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 3,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = KeyedAccount(),
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal([10, 5, 5], sizes);
        Assert.Equal(10, result.TotalRecords);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task CreateAsync_ClientTimeoutOnKeyedBatch_DoesNotGrowAfterSuccessfulSplits()
    {
        var (sut, serviceMock) = BuildSut();
        var sizes = new List<int>();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<CreateMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((req, _) =>
            {
                var count = ((CreateMultipleRequest)req).Targets.Entities.Count;
                sizes.Add(count);
                if (count == 500) throw new TaskCanceledException("HttpClient.Timeout elapsed");
                return Task.FromResult<OrganizationResponse>(new CreateMultipleResponse
                {
                    Results = { ["Ids"] = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray() }
                });
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = KeyedConfig("scope") with
        {
            RecordCounts = new Dictionary<string, int> { ["account"] = 1000 },
            BatchSize = 500,
            MaxRetries = 0,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = KeyedAccount(),
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(1000, result.TotalRecords);
        Assert.Empty(result.Errors);
        Assert.Equal([500, 250, 250, 250], sizes.Take(4));
    }

    [Fact]
    public async Task CreateAsync_ClientTimeoutOnUnkeyedFallback_ReportsUnknownOutcomeWithoutResending()
    {
        // R6: ExecuteMultiple commits per row, so a timed-out fallback batch may also have written
        // some rows; it must be reported unknown rather than offered as a safe retry.
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);
        var sends = 0;
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<ExecuteMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((_, _) =>
            {
                sends++;
                throw new TaskCanceledException("HttpClient.Timeout elapsed");
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 3,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(1, sends);
        var error = Assert.Single(result.Errors);
        Assert.True(error.OutcomeUnknown);
        Assert.False(error.IsTransient);
        Assert.Equal(10, error.RowCount);
        Assert.Contains("outcome unknown", error.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateAsync_AmbiguousExecuteMultipleTransportFailure_IsUnknownWithoutResend()
    {
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);
        var sends = 0;
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<ExecuteMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((_, _) =>
            {
                sends++;
                throw new CommunicationException("connection reset", new HttpRequestException("reset"));
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 3,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(1, sends);
        var error = Assert.Single(result.Errors);
        Assert.True(error.OutcomeUnknown);
        Assert.False(error.IsTransient);
        Assert.Equal(10, error.RowCount);
    }

    [Fact]
    public async Task CreateAsync_ClientTimeoutOnKeyedFallback_SplitsTheBatchOnce()
    {
        // R6: with an alternate key the halves can be resent through ExecuteMultiple, whose duplicate
        // resend is rejected as a duplicate key rather than writing twice.
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);
        var sizes = new List<int>();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<ExecuteMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((req, _) =>
            {
                var count = ((ExecuteMultipleRequest)req).Requests.Count;
                lock (sizes) sizes.Add(count);
                if (count == 10) throw new TaskCanceledException("HttpClient.Timeout elapsed");

                var responses = new ExecuteMultipleResponseItemCollection();
                for (int i = 0; i < count; i++)
                {
                    responses.Add(new ExecuteMultipleResponseItem
                    {
                        RequestIndex = i,
                        Response = new CreateResponse { Results = { ["id"] = Guid.NewGuid() } },
                    });
                }
                return Task.FromResult<OrganizationResponse>(new ExecuteMultipleResponse
                {
                    Results = { ["Responses"] = responses }
                });
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = KeyedConfig("scope") with
        {
            RecordCounts = new Dictionary<string, int> { ["account"] = 10 },
            BatchSize = 10,
            MaxRetries = 3,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = KeyedAccount(),
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal([10, 5, 5], sizes);
        Assert.Equal(10, result.TotalRecords);
        Assert.Empty(result.Errors);
    }

    private static EntityMetadata KeyedAccount(int keyWidth = 20)
    {
        var meta = Meta("account",
            new StringAttributeMetadata { LogicalName = "accountnumber", MaxLength = keyWidth },
            new IntegerAttributeMetadata { LogicalName = "new_code", MinValue = int.MinValue, MaxValue = int.MaxValue });
        meta.GetType().GetProperty("Keys")!.SetValue(meta, new[]
        {
            new EntityKeyMetadata { LogicalName = "number_key", KeyAttributes = ["accountnumber"] },
            new EntityKeyMetadata { LogicalName = "code_key", KeyAttributes = ["new_code"] },
        });
        return meta;
    }

    private static GenerationConfig KeyedConfig(string scope) => new()
    {
        EntityLogicalNames = ["account"],
        RecordCounts = new Dictionary<string, int> { ["account"] = 3 },
        BatchSize = 10,
        AlternateKeyScope = scope,
    };

    private static async Task<(GenerationResult Result, List<Entity> Written)> RunKeyedAsync(
        GenerationConfig config, Func<Entity, bool>? reject = null, int keyWidth = 20)
    {
        var (sut, serviceMock) = BuildSut();
        var written = AnswerCreates(serviceMock, reject);
        var graph = new DependencyGraph();
        graph.AddNode("account");
        var result = await sut.CreateAsync(config,
            new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase) { ["account"] = KeyedAccount(keyWidth) }, graph);
        return (result, written);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(20)]
    public async Task AlternateKeys_AreStableWithinARun_AndDistinctAcrossRuns(int keyWidth)
    {
        // CR-002: keys were a function of row index only, so every re-run collided on key tables.
        var (_, first) = await RunKeyedAsync(KeyedConfig("scope-a"), keyWidth: keyWidth);
        var (_, again) = await RunKeyedAsync(KeyedConfig("scope-a"), keyWidth: keyWidth);
        var (_, other) = await RunKeyedAsync(KeyedConfig("scope-b"), keyWidth: keyWidth);

        Assert.Equal(first.Select(e => e["accountnumber"]), again.Select(e => e["accountnumber"]));
        Assert.Empty(first.Select(e => e["accountnumber"]).Intersect(other.Select(e => e["accountnumber"])));
        Assert.Empty(first.Select(e => e["new_code"]).Intersect(other.Select(e => e["new_code"])));
        Assert.All(first, e => Assert.True(((string)e["accountnumber"]).Length <= keyWidth));
        Assert.Equal(3, first.Select(e => e["accountnumber"]).Distinct().Count());
    }

    private static Task<GenerationResult> RunThreeAccountsAsync(BulkCreator sut, bool reconcile = false)
    {
        var graph = new DependencyGraph();
        graph.AddNode("account");
        return sut.CreateAsync(
            new GenerationConfig
            {
                EntityLogicalNames = ["account"],
                RecordCounts = new Dictionary<string, int> { ["account"] = 3 },
                BatchSize = 1,
                ReconcileAfterRun = reconcile,
            },
            new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
            {
                ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 100 }),
            },
            graph);
    }

    [Fact]
    public async Task CreateAsync_LogsOneSnapshot_PhaseIntervals_AndOneTimingRecordPerBatch()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger);
        AnswerCreates(serviceMock);

        await RunThreeAccountsAsync(sut);

        var lines = logger.Lines;
        Assert.Single(lines, l => l.StartsWith("[run] snapshot:", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("[run] snapshot:", StringComparison.Ordinal)
            && l.Contains("SDK retries n/a, SDK retry pause n/a, connection timeout ", StringComparison.Ordinal));
        foreach (var phase in new[] { "preflight", "prepare", "generate account", "submit account", "backfill", "associate" })
            Assert.Single(lines, l => l.StartsWith($"[timing] phase {phase} ", StringComparison.Ordinal));
        var batches = lines.Where(l => l.StartsWith("[timing] batch account ", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, batches.Count);
        // AnswerCreates rejects CreateMultiple as unsupported, so every batch lands through ExecuteMultiple.
        Assert.All(batches, b => Assert.Contains("ExecuteMultiple", b, StringComparison.Ordinal));
        Assert.All(batches, b => Assert.Contains(", ok, fault none", b, StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("[run] reconcile", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CreateAsync_WithReconcile_LogsRequestedAcknowledgedAndObserved()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger);
        AnswerCreates(serviceMock);
        var count = new Entity("account") { ["n"] = new AliasedValue("account", "accountid", 4) };
        serviceMock
            .Setup(s => s.RetrieveMultipleAsync(It.Is<QueryBase>(q => q is FetchExpression), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntityCollection([count]));

        await RunThreeAccountsAsync(sut, reconcile: true);

        // One more row observed than acknowledged: what a committed batch with a lost response looks like.
        Assert.Contains(logger.Lines, l => l.StartsWith(
            "[run] reconcile account: requested 3, acknowledged 3, observed 4", StringComparison.Ordinal));
        serviceMock.Verify(s => s.RetrieveMultipleAsync(
            It.Is<QueryBase>(q => q is FetchExpression && ((FetchExpression)q).Query.Contains("eq-userid")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WithReconcile_CountsOnlyRowsWrittenAfterThePreRunWatermark()
    {
        // A wall-clock window with a margin counted the previous back-to-back run's rows too.
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger);
        AnswerCreates(serviceMock);
        var watermark = new DateTime(2026, 10, 30, 12, 20, 15, DateTimeKind.Utc);
        serviceMock
            .Setup(s => s.RetrieveMultipleAsync(
                It.Is<QueryBase>(q => q is QueryExpression && ((QueryExpression)q).TopCount == 1),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntityCollection([new Entity("account") { ["modifiedon"] = watermark }]));
        string? countQuery = null;
        serviceMock
            .Setup(s => s.RetrieveMultipleAsync(It.Is<QueryBase>(q => q is FetchExpression), It.IsAny<CancellationToken>()))
            .Callback<QueryBase, CancellationToken>((q, _) => countQuery = ((FetchExpression)q).Query)
            .ReturnsAsync(new EntityCollection([new Entity("account") { ["n"] = new AliasedValue("account", "accountid", 3) }]));

        await RunThreeAccountsAsync(sut, reconcile: true);

        Assert.Contains("""attribute="modifiedon" operator="gt" value="2026-10-30T12:20:15Z""", countQuery, StringComparison.Ordinal);
        Assert.Contains(logger.Lines, l => l.StartsWith(
            "[run] reconcile account: requested 3, acknowledged 3, observed 3 (created by caller, written after 2026-10-30T12:20:15",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task CreateAsync_WithReconcile_ReportsATableWhoseWatermarkReadFailed()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger);
        AnswerCreates(serviceMock);
        serviceMock
            .Setup(s => s.RetrieveMultipleAsync(
                It.Is<QueryBase>(q => q is QueryExpression && ((QueryExpression)q).TopCount == 1),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new FaultException<OrganizationServiceFault>(new OrganizationServiceFault()));

        await RunThreeAccountsAsync(sut, reconcile: true);

        Assert.Contains(logger.Lines, l => l.StartsWith(
            "[run] reconcile account: requested 3, acknowledged 3, observed unavailable (no pre-run watermark)",
            StringComparison.Ordinal));
    }

    private static EntityMetadata IntegerKeyedAccount(int min, int max)
    {
        var meta = Meta("account",
            new IntegerAttributeMetadata { LogicalName = "new_code", MinValue = min, MaxValue = max });
        meta.GetType().GetProperty("Keys")!.SetValue(meta, new[]
        {
            new EntityKeyMetadata { LogicalName = "code_key", KeyAttributes = ["new_code"] },
        });
        return meta;
    }

    private static Task<GenerationResult> RunIntegerKeyedAsync(
        BulkCreator sut, EntityMetadata meta, int count, string scope = "scope-a")
    {
        var graph = new DependencyGraph();
        graph.AddNode("account");
        return sut.CreateAsync(
            KeyedConfig(scope) with { RecordCounts = new Dictionary<string, int> { ["account"] = count }, BatchSize = 1000 },
            new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase) { ["account"] = meta }, graph);
    }

    [Fact]
    public async Task IntegerAlternateKey_StaysInsideARestrictedRange()
    {
        // The old formula multiplied the run offset by 100,000, overflowing any column capped below ~2.1e9.
        var (sut, serviceMock) = BuildSut();
        var written = AnswerCreates(serviceMock);

        await RunIntegerKeyedAsync(sut, IntegerKeyedAccount(0, 99_999), 7_000);

        var codes = written.Select(e => (int)e["new_code"]).ToList();
        Assert.Equal(7_000, codes.Distinct().Count());
        Assert.All(codes, c => Assert.InRange(c, 0, 99_999));
    }

    [Fact]
    public async Task IntegerAlternateKey_DefaultRange_KeepsThePreviousKeyScheme()
    {
        var (sut, serviceMock) = BuildSut();
        var written = AnswerCreates(serviceMock);

        await RunIntegerKeyedAsync(sut, IntegerKeyedAccount(int.MinValue, int.MaxValue), 3);

        var scope = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("scope-a")));
        var baseKey = (int)(scope % 21_000) * 100_000;
        Assert.Equal([baseKey, baseKey + 1, baseKey + 2], written.Select(e => (int)e["new_code"]));
    }

    [Fact]
    public async Task IntegerAlternateKeyRangeTooSmall_FailsBeforeAnyCreateCall()
    {
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);

        var ex = await Assert.ThrowsAsync<DataGenerationException>(() =>
            RunIntegerKeyedAsync(sut, IntegerKeyedAccount(1, 5), 10));

        Assert.Contains("new_code", ex.Message, StringComparison.Ordinal);
        serviceMock.Verify(s => s.ExecuteAsync(
            It.Is<OrganizationRequest>(r => r is CreateMultipleRequest || r is ExecuteMultipleRequest),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    public async Task AlternateKeyTooShort_FailsBeforeAnyCreateCall(int maxLength)
    {
        var (sut, serviceMock) = BuildSut();
        AnswerCreates(serviceMock);
        var meta = KeyedAccount(maxLength);
        var graph = new DependencyGraph();
        graph.AddNode("account");

        var ex = await Assert.ThrowsAsync<DataGenerationException>(() => sut.CreateAsync(
            KeyedConfig("scope-a"),
            new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase) { ["account"] = meta }, graph));

        Assert.Contains("accountnumber", ex.Message, StringComparison.Ordinal);
        Assert.Contains("at least 17", ex.Message, StringComparison.Ordinal);
        serviceMock.Verify(s => s.ExecuteAsync(
            It.Is<OrganizationRequest>(r => r is CreateMultipleRequest || r is ExecuteMultipleRequest),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RowFilter_WritesOnlyTheRejectedRows_WithTheirOriginalValues()
    {
        // CR-002: Retry regenerated rows 0..k-1 (copies of rows already written), not the rejected ones.
        static bool IsRowOne(Entity e) => ((string)e["accountnumber"]).EndsWith("00000001", StringComparison.Ordinal);
        var (result, firstWrite) = await RunKeyedAsync(KeyedConfig("scope-a"), reject: IsRowOne);
        var error = Assert.Single(result.Errors);
        Assert.Equal([1], error.RowIndexes);
        var rejected = firstWrite.Single(IsRowOne);

        var (_, retried) = await RunKeyedAsync(KeyedConfig("scope-a") with
        {
            RowIndexes = new Dictionary<string, IReadOnlyList<int>>(StringComparer.OrdinalIgnoreCase)
            {
                ["account"] = error.RowIndexes,
            },
        });

        var row = Assert.Single(retried);
        Assert.Equal(rejected["accountnumber"], row["accountnumber"]);
        Assert.Equal(rejected["new_code"], row["new_code"]);
    }

    [Fact]
    public void AdaptiveBatchSize_StartsAtConfiguredAndIgnoresCallDuration()
    {
        var sizer = new AdaptiveBatchSize(configured: 500);
        Assert.Equal(500, sizer.Current);

        for (var i = 0; i < 5; i++) sizer.ObserveCall();
        Assert.Equal(500, sizer.Current);

        Assert.Equal(10, new AdaptiveBatchSize(configured: 10).Current);
    }

    [Fact]
    public void AdaptiveBatchSize_HalvesOnTimeoutAndDoublesBackAfterCleanCalls()
    {
        var sizer = new AdaptiveBatchSize(configured: 500);
        sizer.ObserveTimeout();
        sizer.ObserveTimeout();
        Assert.Equal(125, sizer.Current);

        sizer.ObserveCall();
        Assert.Equal(125, sizer.Current);
        sizer.ObserveCall();
        Assert.Equal(250, sizer.Current);
        sizer.ObserveCall();
        sizer.ObserveCall();
        Assert.Equal(500, sizer.Current);

        for (var i = 0; i < 10; i++) sizer.ObserveTimeout();
        Assert.Equal(25, sizer.Current);
    }

    [Fact]
    public async Task CreateAsync_AdaptiveBatchSize_SendsTheConfiguredBatchSize()
    {
        var (sut, serviceMock) = BuildSut();
        var sizes = new List<int>();
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<CreateMultipleRequest>(), It.IsAny<CancellationToken>()))
            .Returns<OrganizationRequest, CancellationToken>((req, _) =>
            {
                var count = ((CreateMultipleRequest)req).Targets.Entities.Count;
                lock (sizes) sizes.Add(count);
                return Task.FromResult<OrganizationResponse>(new CreateMultipleResponse
                {
                    Results = { ["Ids"] = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray() }
                });
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 1000 },
            BatchSize = 500,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(1000, result.TotalRecords);
        Assert.Equal([500, 500], sizes);
    }

    [Fact]
    public async Task CreateAsync_AdaptiveBatchSize_ParallelWorkersSubmitEveryRowOnceWithUniqueBatchIndexes()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger);
        var written = AnswerCreates(serviceMock);
        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 2_000 },
            BatchSize = 500,
            MaxParallelism = 4,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = Meta("account", new StringAttributeMetadata { LogicalName = "name", MaxLength = 100 })
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(2_000, result.TotalRecords);
        Assert.Equal(2_000, written.Count);
        var timingLines = logger.Lines.Where(l => l.StartsWith("[timing] batch account ", StringComparison.Ordinal)).ToArray();
        var indexes = timingLines.Select(l => int.Parse(l.Split(' ')[3].Split('/')[0])).Order().ToArray();
        Assert.Equal(Enumerable.Range(1, timingLines.Length), indexes);
    }

    [Fact]
    public async Task CreateAsync_IdenticalBatchFailures_AreSummarisedOncePerTable()
    {
        var logger = new RecordingLogger<BulkCreator>();
        var (sut, serviceMock) = BuildSut(logger);
        serviceMock
            .Setup(s => s.ExecuteAsync(It.IsAny<OrganizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrganizationRequest request, CancellationToken _) =>
            {
                if (request is CreateMultipleRequest)
                    throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault
                    {
                        ErrorCode = unchecked((int)0x80040800),
                    });

                if (request is ExecuteMultipleRequest executeMultiple)
                {
                    var responses = new ExecuteMultipleResponseItemCollection();
                    for (var index = 0; index < executeMultiple.Requests.Count; index++)
                    {
                        if (index < 2)
                        {
                            responses.Add(new ExecuteMultipleResponseItem
                            {
                                RequestIndex = index,
                                Fault = new OrganizationServiceFault
                                {
                                    ErrorCode = -2147220969,
                                    Message = "Attribute validation error",
                                },
                            });
                        }
                        else
                        {
                            responses.Add(new ExecuteMultipleResponseItem
                            {
                                RequestIndex = index,
                                Response = new CreateResponse { Results = { ["id"] = Guid.NewGuid() } },
                            });
                        }
                    }

                    return new ExecuteMultipleResponse { Results = { ["Responses"] = responses } };
                }

                return new OrganizationResponse();
            });

        var graph = new DependencyGraph();
        graph.AddNode("account");
        var config = new GenerationConfig
        {
            EntityLogicalNames = ["account"],
            RecordCounts = new Dictionary<string, int> { ["account"] = 30 },
            BatchSize = 10,
            MaxRetries = 0,
            MaxParallelism = 1,
        };
        var metadata = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase)
        {
            ["account"] = new EntityMetadata { LogicalName = "account" }
        };

        var result = await sut.CreateAsync(config, metadata, graph);

        Assert.Equal(6, result.Errors.Count);
        Assert.Equal([0, 1, 10, 11, 20, 21], result.Errors.SelectMany(error => error.RowIndexes).Order());
        Assert.Single(logger.Lines, line => line.StartsWith(
            "account: 3 batch(es) (6 rows) failed with: Attribute validation error", StringComparison.Ordinal));
    }
}
