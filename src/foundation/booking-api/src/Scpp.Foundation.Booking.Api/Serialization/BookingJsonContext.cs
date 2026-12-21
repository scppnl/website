using System.Text.Json.Serialization;
using Scpp.Shared.Api.Hosting.Responses;
using Scpp.Foundation.Booking.Api.Logging;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Foundation.Booking.Api.WebKeys.Bold;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WebKeys.WebKeyRecord))]
[JsonSerializable(typeof(WebKeys.KmsEncryptRequest))]
[JsonSerializable(typeof(WebKeys.KmsDecryptRequest))]
[JsonSerializable(typeof(WebKeys.KmsEncryptResponse))]
[JsonSerializable(typeof(WebKeys.KmsDecryptResponse))]
[JsonSerializable(typeof(WebKeys.KmsErrorResponse))]
[JsonSerializable(typeof(BoldCredentials))]
[JsonSerializable(typeof(BoldShare[]))]
[JsonSerializable(typeof(BoldError))]
[JsonSerializable(typeof(BoldUser))]
[JsonSerializable(typeof(BoldUser[]))]
[JsonSerializable(typeof(BoldCreateUserRequest))]
[JsonSerializable(typeof(BoldCreateUserResponse))]
[JsonSerializable(typeof(BoldCreateShareRequest))]
[JsonSerializable(typeof(BoldCreateShareResponse))]
[JsonSerializable(typeof(BookingRequestDto))]
[JsonSerializable(typeof(TurnstileResponse))]
[JsonSerializable(typeof(BookingReceipt))]
[JsonSerializable(typeof(BookingStatus))]
[JsonSerializable(typeof(BookingSource))]
[JsonSerializable(typeof(BookingHistoryEvent))]
[JsonSerializable(typeof(ApiResponse<BookingCreatedDto>))]
[JsonSerializable(typeof(ApiResponse<BookingAvailabilityDto>))]
[JsonSerializable(typeof(ApiResponse<BookingDto>))]
[JsonSerializable(typeof(ApiResponse<BookingDto[]>))]
[JsonSerializable(typeof(BookingStatusUpdateDto))]
[JsonSerializable(typeof(BookingEditDto))]
internal partial class BookingJsonContext : JsonSerializerContext;
