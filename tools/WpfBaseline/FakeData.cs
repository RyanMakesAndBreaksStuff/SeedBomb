using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using SeedBomb.Core.Contracts;
using SeedBomb.Core.Rules;
using SeedBomb.Services.Connections;
using SeedBomb.Services.Dataverse;
using SeedBomb.Services.History;
using SeedBomb.Services.Profiles;

namespace SeedBomb.WpfBaseline;

internal static class FakeData
{
    public const string Host = "contoso.crm.dynamics.com";
    public const string User = "Alex Example";
    public const int Seed = 12345;
    public const string RunLabel = "baseline-20260119";
    public static Guid RunId { get; } = Id(90);

    public static IReadOnlyList<EntitySummary> Entities { get; } =
    [
        new("account", "Account", false),
        new("contact", "Contact", false),
        new("opportunity", "Opportunity", false),
    ];

    public static IReadOnlyList<LookupRecord> LookupRows { get; } =
        new[] { "Alpine", "Blue Yonder", "Coho", "Fabrikam", "Fourth Coffee", "Northwind", "Tailspin", "Woodgrove" }
            .Select((name, i) => new LookupRecord(
                new LookupRuleValue("account", Id(200 + i), name), "Jan 12, 2026", User))
            .ToArray();

    public static List<ConnectionProfile> CreateConnections() =>
    [
        new()
        {
            Id = Id(1), Name = "Contoso Dev", EnvironmentUrl = $"https://{Host}",
            EnvironmentType = EnvironmentType.Development, AuthType = AuthType.OAuth,
            ClientId = Id(10).ToString(),
        },
        new()
        {
            Id = Id(2), Name = "Contoso Test", EnvironmentUrl = $"https://{Host}",
            EnvironmentType = EnvironmentType.Test, AuthType = AuthType.ClientSecret,
            ClientId = Id(11).ToString(), TenantId = Id(12).ToString(), HasSavedSecret = true,
        },
    ];

    public static IReadOnlyList<Profile> CreateProfiles() =>
    [
        new(Profile.CurrentProfileVersion, "account-smoke", "A small account-only smoke run.", Seed,
            [Table("account", 50)]),
        new(Profile.CurrentProfileVersion, "contact-acct", "Contact and account fixtures for development.", Seed,
            [Table("account", 100), Table("contact", 250), Table("opportunity", 150)]),
        new(Profile.CurrentProfileVersion, "sales-demo", "Opportunity data for a sales walkthrough.", Seed,
            [Table("opportunity", 300)]),
    ];

    public static string NameColumn(string table) => table == "contact" ? "fullname" : "name";

    public static EntityMetadata CreateMetadata(string table)
    {
        var entity = Entities.Single(e => e.LogicalName == table);
        var metadata = new EntityMetadata
        {
            LogicalName = table,
            DisplayName = new Label(entity.DisplayName, 1033),
        };
        SetMetadata(metadata, nameof(EntityMetadata.PrimaryIdAttribute), table + "id");
        SetMetadata(metadata, nameof(EntityMetadata.PrimaryNameAttribute), NameColumn(table));
        AttributeMetadata[] attributes =
        [
                Column(new StringAttributeMetadata { MaxLength = 100 }, NameColumn(table), "Name", required: true),
                Column(new StringAttributeMetadata { MaxLength = 100 }, "reference", "External Reference", required: true),
                Column(new StringAttributeMetadata { MaxLength = 100 }, "emailaddress1", "Email"),
                Column(new MemoAttributeMetadata { MaxLength = 1000 }, "description", "Description"),
                Column(new IntegerAttributeMetadata(), "employees", "Employees"),
                Column(new DecimalAttributeMetadata(), "rating", "Rating"),
                Column(new MoneyAttributeMetadata(), "budget", "Budget"),
                Column(new BooleanAttributeMetadata(), "isactive", "Active"),
                Column(new DateTimeAttributeMetadata(), "targetdate", "Target Date"),
                Column(CreateAccountLookup(), "parentaccountid", "Parent Account"),
                Column(new UniqueIdentifierAttributeMetadata(), table + "id", "Record ID", creatable: false),
                Column(new DateTimeAttributeMetadata(), "createdon", "Created On", creatable: false),
        ];
        SetMetadata(metadata, nameof(EntityMetadata.Attributes), attributes);
        return metadata;
    }

    private static void SetMetadata(EntityMetadata metadata, string name, object value)
    {
        var property = typeof(EntityMetadata).GetProperty(name)
            ?? throw new MissingMemberException(nameof(EntityMetadata), name);
        property.SetValue(metadata, value);
    }

    public static LookupAttributeMetadata CreateAccountLookup() =>
        new() { LogicalName = "parentaccountid", Targets = ["account"] };

    private static AttributeMetadata Column(
        AttributeMetadata attribute, string logicalName, string label, bool creatable = true, bool required = false)
    {
        attribute.LogicalName = logicalName;
        attribute.DisplayName = new Label(label, 1033);
        attribute.IsValidForCreate = creatable;
        attribute.RequiredLevel = new AttributeRequiredLevelManagedProperty(
            required ? AttributeRequiredLevel.ApplicationRequired : AttributeRequiredLevel.None);
        return attribute;
    }

    private static ProfileTable Table(string table, int count) =>
        new(table, count, new Dictionary<string, FieldRule>
        {
            [NameColumn(table)] = new PatternRule("Demo-{seq:0000}"),
        });

    public static List<RunRecord> CreateHistory() =>
    [
        History(19, ["Account", "Contact", "Opportunity"], 494, true),
        History(18, ["Account", "Contact"], 347, false, rejected: 3),
        History(17, ["Contact"], 82, false, cancelled: true),
        History(16, ["Opportunity"], 0, false),
        History(15, ["Contact", "Opportunity"], 660, true),
        History(14, ["Account"], 98, false, rejected: 2),
    ];

    private static RunRecord History(
        int day, string[] tables, int written, bool succeeded, int rejected = 0, bool cancelled = false)
    {
        var localTime = new DateTime(2026, 1, day, 14, 30, 0);
        var timestamp = new DateTimeOffset(localTime, TimeZoneInfo.Local.GetUtcOffset(localTime));
        return new(Id(100 + day), timestamp,
            tables, written, TimeSpan.FromSeconds(32), succeeded, rejected, Host, User, "contact-acct",
            ["Preparing the generation plan.", $"{written} rows written."], cancelled);
    }

    public static GenerationResult CreateResult() =>
        new()
        {
            CreatedRecords = new Dictionary<string, IReadOnlyList<Guid>>
            {
                ["account"] = Enumerable.Range(1000, 100).Select(Id).ToArray(),
                ["contact"] = Enumerable.Range(2000, 246).Select(Id).ToArray(),
                ["opportunity"] = Enumerable.Range(3000, 148).Select(Id).ToArray(),
            },
            Elapsed = TimeSpan.FromSeconds(32),
            Errors =
            [
                new("contact", "The request timed out before the batch was written.", null, 4, true)
                    { RowIndexes = [246, 247, 248, 249] },
                new("opportunity", "The required field Topic was empty.", null, 2)
                    { RowIndexes = [148, 149] },
            ],
        };

    private static Guid Id(int value) => new(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
}
