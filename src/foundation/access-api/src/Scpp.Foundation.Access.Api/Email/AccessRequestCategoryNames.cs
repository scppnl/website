using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>The Dutch category names used in request emails.</summary>
internal static class AccessRequestCategoryNames
{
    internal static string Label(AccessRequestCategory? category) => category switch
    {
        AccessRequestCategory.RegularMeeting => "Draaidag",
        AccessRequestCategory.OtherMeeting => "Afwijkende draaidag",
        AccessRequestCategory.Camp => "Kamp",
        AccessRequestCategory.Equipment => "Ophalen/uitleen materiaal",
        AccessRequestCategory.Programme => "Voorbereiden/opruimen programma",
        AccessRequestCategory.Other => "Overig",
        _ => "Niet opgegeven",
    };
}
