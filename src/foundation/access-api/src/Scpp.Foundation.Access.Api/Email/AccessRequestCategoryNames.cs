using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Contracts;
using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>The Dutch category names used in request emails.</summary>
internal static class AccessRequestCategoryNames
{
    internal static string Label(string? category)
    {
        if (!EnumWireName.TryParse(category, AccessJsonContext.Default.AccessRequestCategory, out var known)) {
            return category ?? "Niet opgegeven";
        }

        return known switch
        {
            AccessRequestCategory.RegularMeeting => "Draaidag",
            AccessRequestCategory.OtherMeeting => "Afwijkende draaidag",
            AccessRequestCategory.Camp => "Kamp",
            AccessRequestCategory.Equipment => "Ophalen/uitleen materiaal",
            AccessRequestCategory.Programme => "Voorbereiden/opruimen programma",
            AccessRequestCategory.Other => "Overig",
            _ => category ?? "Niet opgegeven",
        };
    }
}
