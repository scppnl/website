namespace Scpp.Foundation.Access.Api.Bold;

internal static class BoldEndpoints
{
    /// <summary>Named so that tests can replace Bold.</summary>
    internal const string Client = "bold";

    /// <summary>Fixed, so a configuration mistake can never send the API key somewhere else.</summary>
    internal static readonly Uri BaseAddress = new("https://api.boldsmartlock.com/");
}
