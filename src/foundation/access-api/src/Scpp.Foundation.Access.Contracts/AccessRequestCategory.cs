using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

[JsonConverter(typeof(StrictStringEnumConverter<AccessRequestCategory>))]
public enum AccessRequestCategory
{
    [JsonStringEnumMemberName("draaidag")]
    RegularMeeting = 1,

    [JsonStringEnumMemberName("afwijkende-draaidag")]
    OtherMeeting = 2,

    [JsonStringEnumMemberName("kamp")]
    Camp = 4,

    [JsonStringEnumMemberName("ophalen-uitleen-materiaal")]
    Equipment = 8,

    [JsonStringEnumMemberName("voorbereiden-opruimen-programma")]
    Programme = 16,

    [JsonStringEnumMemberName("overig")]
    Other = 32,
}
