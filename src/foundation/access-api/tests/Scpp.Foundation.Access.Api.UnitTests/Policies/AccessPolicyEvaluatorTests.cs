using System.Text.Json;
using Scpp.Foundation.Access.Api.Policies;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Policies;

[TestClass]
public sealed class AccessPolicyEvaluatorTests
{
    // A week without a change of the clocks, from its Monday.
    private static readonly DateOnly Monday = new(2027, 3, 1);
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    private static readonly IReadOnlyList<PolicyCase> Cases = JsonSerializer.Deserialize<PolicyCase[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "policy-cases.json")),
        new JsonSerializerOptions(JsonSerializerDefaults.Web) { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })!;

    public static IEnumerable<object[]> Names => Cases.Select(testCase => new object[] { testCase.Name });

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void TheSharedCaseComesOutAsThePolicyPageSays(string name)
    {
        var testCase = Cases.Single(candidate => candidate.Name == name);
        var request = testCase.Request;
        var startDate = Monday.AddDays(request.StartDay);

        var evaluation = AccessPolicyEvaluator.Evaluate(
            Value(testCase.Category, AccessJsonContext.Default.AccessRequestCategory),
            Rules(testCase.Policy),
            new PolicyRequest([.. request.Locks.Select(Lock)], At(startDate, request.Start), At(startDate.AddDays(request.DepartureOffset), request.End)),
            new PolicyRequester { IsGroupMember = testCase.Policy.Groups.Contains(request.Group), ApprovedThisMonth = request.ApprovedThisMonth });

        Assert.AreEqual(testCase.Expected.Outcome, evaluation.Outcome.ToString().ToLowerInvariant());
        CollectionAssert.AreEqual(testCase.Expected.Reasons, evaluation.Reasons.ToArray(), string.Join(',', evaluation.Reasons));
    }

    [TestMethod]
    public void ACampOverAChangeOfTheClocksLastsWhatTheCalendarShows()
    {
        // The clocks go forward in the night of 27 to 28 March 2027, so these 48 calendar hours are 47 elapsed ones.
        var request = new PolicyRequest([AccessLockId.FrontDoorLargeBuilding], At(new(2027, 3, 27), 600), At(new(2027, 3, 29), 600));
        var policy = AccessPolicyDefaults.For(AccessRequestCategory.Camp).Rules with
        {
            Mode = AccessPolicyMode.Auto, Groups = ["leiding@scpp.nl"], Days = [5, 6, 0], AllowOvernight = true, MaximumDuration = 47 * 60,
        };

        var reasons = AccessPolicyEvaluator.StaticReasons(AccessRequestCategory.Camp, policy, request);

        Assert.AreEqual(TimeSpan.FromHours(47), request.End - request.Start);
        CollectionAssert.AreEqual(new[] { PolicyReasonCodes.Duration }, reasons.ToArray());
    }

    [TestMethod]
    [DataRow(-1, 0, PolicyReasonCodes.Window)]
    [DataRow(0, 1, PolicyReasonCodes.Window)]
    public void ASecondPastTheWindowIsPastIt(int secondsBeforeStart, int secondsAfterEnd, string reason)
    {
        var policy = AccessPolicyDefaults.For(AccessRequestCategory.Other).Rules with { Groups = ["leiding@scpp.nl"], MaximumDuration = 14 * 60 };
        var request = new PolicyRequest([AccessLockId.FrontDoorLargeBuilding],
            At(Monday, policy.Start).AddSeconds(secondsBeforeStart), At(Monday, policy.End).AddSeconds(secondsAfterEnd));

        var reasons = AccessPolicyEvaluator.StaticReasons(AccessRequestCategory.Other, policy, request);

        CollectionAssert.AreEqual(new[] { reason }, reasons.ToArray());
    }

    [TestMethod]
    public void ASecondPastTheLongestDurationIsPastIt()
    {
        var policy = AccessPolicyDefaults.For(AccessRequestCategory.Other).Rules with { Groups = ["leiding@scpp.nl"] };
        var start = At(Monday, policy.Start);
        var request = new PolicyRequest([AccessLockId.FrontDoorLargeBuilding], start, start.AddMinutes(policy.MaximumDuration).AddSeconds(1));

        var reasons = AccessPolicyEvaluator.StaticReasons(AccessRequestCategory.Other, policy, request);

        CollectionAssert.AreEqual(new[] { PolicyReasonCodes.Duration }, reasons.ToArray());
    }

    [TestMethod]
    public void TheDefaultsAreValidAndApproveNothing()
    {
        foreach (var category in Enum.GetValues<AccessRequestCategory>()) {
            var policy = AccessPolicyDefaults.For(category);

            Assert.IsEmpty(AccessPolicyValidator.Validate(category, policy.Rules), category.ToString());
            Assert.AreEqual(AccessPolicyMode.Review, policy.Rules.Mode, category.ToString());
            Assert.IsEmpty(policy.Rules.Groups, category.ToString());
            Assert.AreEqual(StoredAccessPolicy.Unsaved, policy.Revision, category.ToString());
        }
    }

    private static AccessPolicyRules Rules(PolicyCaseRules rules) => new()
    {
        Mode = Value(rules.Mode, AccessJsonContext.Default.AccessPolicyMode),
        Groups = rules.Groups,
        MonthlyLimit = rules.MonthlyLimit,
        Days = rules.Days,
        Start = rules.Start,
        End = rules.End,
        MaximumDuration = rules.MaximumDuration,
        Locks = [.. rules.Locks.Select(Lock)],
        AllowOvernight = rules.AllowOvernight,
    };

    private static AccessLockId Lock(string name) => Value(name, AccessJsonContext.Default.AccessLockId);

    private static TEnum Value<TEnum>(string name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<TEnum> typeInfo)
        where TEnum : struct, Enum
    {
        Assert.IsTrue(EnumWireName.TryParse(name, typeInfo, out var value), name);
        return value;
    }

    /// <summary>Minute 1440 is the midnight at the end of the date.</summary>
    private static DateTimeOffset At(DateOnly date, int minute)
    {
        var local = date.ToDateTime(TimeOnly.MinValue).AddMinutes(minute);
        return new DateTimeOffset(local, Amsterdam.GetUtcOffset(local)).ToUniversalTime();
    }
}
