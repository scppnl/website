namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>Where the dayparts that reservations hold are kept: the booking API's slot documents, which hold no personal data.</summary>
internal interface IBookedSlotReader
{
    /// <summary>
    /// The held dayparts that share time with the period from <paramref name="from"/> to <paramref name="to"/>. Throws
    /// <see cref="Google.GoogleUnavailableException"/> when they could not be read or what was read is unusable.
    /// </summary>
    Task<IReadOnlyList<BookedSlot>> ReadAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
