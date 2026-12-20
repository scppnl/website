using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>How long after a share has ended Bold removes it by itself (<c>autoRemoveAfter</c> of <c>POST /v2/shares</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BoldAutoRemoveAfter>))]
internal enum BoldAutoRemoveAfter
{
    [JsonStringEnumMemberName("WEEK")]
    Week,

    [JsonStringEnumMemberName("MONTH")]
    Month,

    [JsonStringEnumMemberName("YEAR")]
    Year,
}
