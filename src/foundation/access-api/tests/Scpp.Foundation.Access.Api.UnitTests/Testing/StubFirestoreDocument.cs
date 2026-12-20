using System.Text.Json.Nodes;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal sealed class StubFirestoreDocument(JsonObject fields, string updateTime)
{
    internal JsonObject Fields { get; } = fields;

    internal string UpdateTime { get; set; } = updateTime;
}
