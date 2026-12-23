using System.Globalization;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Firestore;
using EnumWireName = Scpp.Foundation.Access.Api.Storage.EnumWireName;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>The document of one category in <c>access-policies</c>; its id is the category's wire name.</summary>
internal static class AccessPolicyDocument
{
    internal static readonly string[] Fields =
    [
        "mode", "groups", "monthlyLimit", "days", "start", "end", "maximumDuration", "locks", "allowOvernight", "updatedAt", "updatedBy",
    ];

    internal static HttpContent ToContent(AccessPolicyRules rules, AccessRequestPerson by, DateTimeOffset at) =>
        FirestoreContent.Fields(fields => {
            fields.Text("mode", EnumWireName.Of(rules.Mode, AccessJsonContext.Default.AccessPolicyMode));
            fields.TextArray("groups", rules.Groups);
            // Left out, and so removed by the update mask, when there is no limit.
            if (rules.MonthlyLimit is { } limit) {
                fields.Integer("monthlyLimit", limit);
            }

            fields.TextArray("days", rules.Days.Select(day => day.ToString(CultureInfo.InvariantCulture)));
            fields.Integer("start", rules.Start);
            fields.Integer("end", rules.End);
            fields.Integer("maximumDuration", rules.MaximumDuration);
            fields.TextArray("locks", rules.Locks.Select(id => EnumWireName.Of(id, AccessJsonContext.Default.AccessLockId)));
            fields.Flag("allowOvernight", rules.AllowOvernight);
            fields.Instant("updatedAt", at);
            fields.Map("updatedBy", person => {
                person.Text("email", by.Email);
                if (by.Name is { } name) {
                    person.Text("name", name);
                }
            });
        });

    /// <summary>A document that does not have the shape this API writes is not trusted and not guessed at.</summary>
    /// <exception cref="FirestoreException">The document has an unexpected shape.</exception>
    internal static StoredAccessPolicy Read(AccessRequestCategory category, FirestoreDocument document) => document.Read(stored => {
        var fields = stored.Fields;
        var rules = new AccessPolicyRules
        {
            Mode = Value(FirestoreFieldReader.Text(fields, "mode"), AccessJsonContext.Default.AccessPolicyMode),
            Groups = FirestoreFieldReader.TextArray(fields, "groups"),
            MonthlyLimit = fields.TryGetProperty("monthlyLimit", out _) ? Number(fields, "monthlyLimit") : null,
            Days = [.. FirestoreFieldReader.TextArray(fields, "days").Select(Day)],
            Start = Number(fields, "start"),
            End = Number(fields, "end"),
            MaximumDuration = Number(fields, "maximumDuration"),
            Locks = [.. FirestoreFieldReader.TextArray(fields, "locks").Select(name => Value(name, AccessJsonContext.Default.AccessLockId))],
            AllowOvernight = FirestoreFieldReader.Flag(fields, "allowOvernight"),
        };
        if (AccessPolicyValidator.Validate(category, rules).Count > 0) {
            throw new FormatException("The policy holds values this API does not save.");
        }

        var by = FirestoreFieldReader.Map(fields, "updatedBy");
        return new StoredAccessPolicy
        {
            Category = category,
            Rules = rules,
            Revision = stored.UpdateTime,
            UpdatedAt = FirestoreFieldReader.Instant(fields, "updatedAt"),
            UpdatedBy = new(FirestoreFieldReader.Text(by, "email"),
                by.TryGetProperty("name", out _) ? FirestoreFieldReader.Text(by, "name") : null),
        };
    });

    // A number that does not fit is a document of an unexpected shape like any other, so it is reported as a format error.
    private static int Number(System.Text.Json.JsonElement fields, string name) =>
        FirestoreFieldReader.Integer(fields, name) is var value and <= int.MaxValue ? (int)value : throw new FormatException("Too large.");

    private static int Day(string day) =>
        day.Length == 1 && char.IsAsciiDigit(day[0]) ? day[0] - '0' : throw new FormatException("Not a day.");

    private static TEnum Value<TEnum>(string name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<TEnum> typeInfo)
        where TEnum : struct, Enum =>
        EnumWireName.TryParse(name, typeInfo, out var value) ? value : throw new FormatException("Unknown value.");
}
