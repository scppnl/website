using System.Globalization;
using System.Text.Json;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

internal sealed class BoldShare
{
    public long Id { get; init; }

    /// <summary>Missing on shares made elsewhere.</summary>
    public string? ExternalId { get; init; }

    /// <summary>It opens a door: never logged.</summary>
    public string? WebKey { get; init; }

    public BoldShareSource? Source { get; init; }

    public BoldShareReceiver? Receiver { get; init; }

    public string? StartDate { get; init; }

    public string? StartTime { get; init; }

    public string? EndDate { get; init; }

    public string? EndTime { get; init; }

    public JsonElement? Schedule { get; init; }

    /// <summary>
    /// A link is only as good as the access behind it, and a share is recovered by an id that something else could have made too:
    /// everything must be what was asked for, and nothing may widen it (a schedule makes the share recur).
    /// </summary>
    internal bool Grants(BoldCreateShareRequest wanted) =>
        SameSource(wanted.Source) && Receiver?.User?.Id == wanted.Receiver.UserId &&
        SameDate(StartDate, wanted.StartDate) && SameTime(StartTime, wanted.StartTime) &&
        SameDate(EndDate, wanted.EndDate) && SameTime(EndTime, wanted.EndTime) && HasNoSchedule;

    private bool HasNoSchedule => Schedule is not { } schedule ||
        schedule.ValueKind == JsonValueKind.Null || schedule is { ValueKind: JsonValueKind.Array } && schedule.GetArrayLength() == 0;

    private bool SameSource(BoldShareSourceRequest wanted) => wanted switch
    {
        { DeviceId: { } device } => Source is { Device.Id: var listed, DeviceGroup: null } && listed == device,
        { DeviceGroupId: { } group } => Source is { DeviceGroup.Id: var listed, Device: null } && listed == group,
        _ => false,
    };

    private static bool SameDate(string? listed, string wanted) =>
        DateOnly.TryParse(listed, CultureInfo.InvariantCulture, out var date) && date == DateOnly.Parse(wanted, CultureInfo.InvariantCulture);

    private static bool SameTime(string? listed, string wanted) =>
        TimeOnly.TryParse(listed, CultureInfo.InvariantCulture, out var time) && time == TimeOnly.Parse(wanted, CultureInfo.InvariantCulture);
}
