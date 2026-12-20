using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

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
