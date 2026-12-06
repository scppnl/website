using System.Text.Json;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>Reads the parts of the shared response envelope the tests assert on.</summary>
internal static class ApiBody
{
    internal static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var envelope = await EnvelopeAsync(response);
        return envelope.GetProperty("data");
    }

    internal static async Task<JsonElement> ErrorAsync(HttpResponseMessage response)
    {
        var envelope = await EnvelopeAsync(response);
        return envelope.GetProperty("error");
    }

    /// <summary>The per-field messages of a validation error.</summary>
    internal static async Task<JsonElement> FieldsAsync(HttpResponseMessage response)
    {
        var error = await ErrorAsync(response);
        return error.GetProperty("fields");
    }

    internal static async Task<JsonElement> EnvelopeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }
}
