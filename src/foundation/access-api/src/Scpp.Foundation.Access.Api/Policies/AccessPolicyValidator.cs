using System.Text.RegularExpressions;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>
/// The ranges and steps of the policy page. A rule that is only incomplete (no groups, days or locks, no limit, or an end before the
/// start) is accepted: it approves nothing, and the page shows it as incomplete.
/// </summary>
internal static partial class AccessPolicyValidator
{
    internal const int Saturday = 5;
    internal const int MaxGroups = 10;
    internal const int MaxMonthlyLimit = 999;
    internal const int CampMaximum = 4 * 24 * 60;
    internal const int OrdinaryMaximum = 14 * 60;
    internal const int FirstMinute = 8 * 60;
    internal const int LastMinute = 22 * 60;
    private const int TimeStep = 15;
    private const int CampDurationStep = 60;
    private const int OrdinaryDurationStep = 30;
    private const int MaxAddressLength = 254;

    /// <summary>The rules as they are stored: the group addresses trimmed and lowercased.</summary>
    internal static AccessPolicyRules Normalize(AccessPolicyRulesDto rules) => new()
    {
        Mode = rules.Mode,
        Groups = [.. (rules.Groups ?? []).Select(group => group?.Trim().ToLowerInvariant() ?? "")],
        MonthlyLimit = rules.MonthlyLimit,
        Days = rules.Days ?? [],
        Start = rules.Start,
        End = rules.End,
        MaximumDuration = rules.MaximumDuration,
        Locks = rules.Locks ?? [],
        AllowOvernight = rules.AllowOvernight,
    };

    internal static IReadOnlyDictionary<string, string[]> Validate(AccessRequestCategory category, AccessPolicyRules rules)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Enum.IsDefined(rules.Mode)) {
            errors["mode"] = ["Choose what happens to a request."];
        }

        AddListErrors(category, rules, errors);
        AddNumberErrors(category, rules, errors);
        return errors;
    }

    private static void AddListErrors(AccessRequestCategory category, AccessPolicyRules rules, Dictionary<string, string[]> errors)
    {
        if (rules.Groups.Count > MaxGroups || !IsUnique(rules.Groups) || !rules.Groups.All(IsGroupAddress)) {
            errors["groups"] = [$"Give at most {MaxGroups} different e-mail addresses of groups."];
        }

        if (!IsUnique(rules.Days) || rules.Days.Any(day => day is < 0 or > 6)) {
            errors["days"] = ["Choose each day at most once, from 0 (Monday) to 6 (Sunday)."];
        }

        if (category == AccessRequestCategory.RegularMeeting && !rules.Days.SequenceEqual([Saturday])) {
            errors["days"] = ["A regular meeting is on Saturday only."];
        }

        if (!IsUnique(rules.Locks) || !rules.Locks.All(Enum.IsDefined)) {
            errors["locks"] = ["Choose each lock at most once."];
        }
    }

    private static void AddNumberErrors(AccessRequestCategory category, AccessPolicyRules rules, Dictionary<string, string[]> errors)
    {
        if (rules.MonthlyLimit is < 1 or > MaxMonthlyLimit) {
            errors["monthlyLimit"] = [$"Give a limit of 1 to {MaxMonthlyLimit}, or none."];
        }

        if (!IsStep(rules.Start, FirstMinute, LastMinute - TimeStep, TimeStep)) {
            errors["start"] = ["The start is a quarter of an hour from 08:00 to 21:45."];
        }

        if (!IsStep(rules.End, FirstMinute + TimeStep, LastMinute, TimeStep)) {
            errors["end"] = ["The end is a quarter of an hour from 08:15 to 22:00."];
        }

        if (!IsDuration(category, rules.MaximumDuration)) {
            errors["maximumDuration"] = [category == AccessRequestCategory.Camp
                ? "Give whole hours, at most 96."
                : "Give half hours, at most 14 hours."];
        }
    }

    internal static bool IsDuration(AccessRequestCategory category, int minutes)
    {
        var camp = category == AccessRequestCategory.Camp;
        var step = camp ? CampDurationStep : OrdinaryDurationStep;
        return IsStep(minutes, step, camp ? CampMaximum : OrdinaryMaximum, step);
    }

    private static bool IsStep(int value, int minimum, int maximum, int step) => value >= minimum && value <= maximum && value % step == 0;

    private static bool IsUnique<T>(IReadOnlyList<T> values) => values.Distinct().Count() == values.Count;

    private static bool IsGroupAddress(string address) => address.Length <= MaxAddressLength && GroupAddress().IsMatch(address);

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._+-]*@[a-z0-9-]+(?:\.[a-z0-9-]+)+\z")]
    private static partial Regex GroupAddress();
}
