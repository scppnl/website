namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>Someone who requested or decided on access, as stored.</summary>
internal sealed record AccessRequestPerson(string Email, string? Name);
