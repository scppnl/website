namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>What became of a conditional update of a request.</summary>
internal enum AccessRequestUpdateResult
{
    Updated,

    /// <summary>The document is gone: it was deleted when its retention ended.</summary>
    NotFound,

    /// <summary>Someone else changed the document after it was read; nothing was written.</summary>
    Conflict,
}
