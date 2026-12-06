using System.Text.Json.Nodes;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>A document in the stub Firestore: its fields in the REST format and the version Firestore calls <c>updateTime</c>.</summary>
internal sealed class StubFirestoreDocument(JsonObject fields, string updateTime)
{
    internal JsonObject Fields { get; } = fields;

    internal string UpdateTime { get; set; } = updateTime;
}
