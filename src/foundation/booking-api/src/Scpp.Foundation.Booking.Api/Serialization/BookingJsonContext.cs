using System.Text.Json.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Shared.Api.Hosting.Responses;
using Scpp.Foundation.Booking.Api.Logging;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(BookingRequestDto))]
[JsonSerializable(typeof(TurnstileResponse))]
[JsonSerializable(typeof(BookingReceipt))]
[JsonSerializable(typeof(BookingStatus))]
[JsonSerializable(typeof(BookingSource))]
[JsonSerializable(typeof(BookingHistoryEvent))]
[JsonSerializable(typeof(ApiResponse<BookingCreatedDto>))]
[JsonSerializable(typeof(ApiResponse<BookingAvailabilityDto>))]
internal partial class BookingJsonContext : JsonSerializerContext;
