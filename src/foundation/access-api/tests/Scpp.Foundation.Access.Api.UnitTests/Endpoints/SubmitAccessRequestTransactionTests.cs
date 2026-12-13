using System.Net;
using System.Text.Json.Nodes;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>
/// A reservation can be approved while Bold is being asked, after the first check and before the request is written. The request is
/// therefore created in a Firestore transaction that has read the slots of its period again: when a slot has been held since, the
/// request is not stored.
/// </summary>
[TestClass]
public sealed class SubmitAccessRequestTransactionTests
{
    // Whole seconds, as the API reads them.
    private static readonly DateTimeOffset Start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddDays(10).ToUnixTimeSeconds());
    private static readonly TimeSpan Duration = TimeSpan.FromHours(2);

    private static Task<HttpResponseMessage> SubmitAsync(AccessTestHost host) =>
        host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(new TokenSpec { Email = "mila@scpp.nl" }),
            AccessTestHost.SubmitJson(Start, Duration));

    private static async Task AssertReservedAndNothingStoredAsync(AccessTestHost host, HttpResponseMessage response)
    {
        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("period-reserved", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.AreEqual(0, host.Cloud.Writes, "nothing is stored");
        Assert.IsEmpty(host.Gmail.Mail, "the board is not mailed");
    }

    [TestMethod]
    public async Task AReservationApprovedWhileBoldIsBeingAskedStopsTheRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Bold.AddUser("mila@scpp.nl", 5201);
        var asked = false;
        host.Bold.BeforeUserSearchAsync = () => {
            asked = true;
            host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4));
            return Task.CompletedTask;
        };

        using var response = await SubmitAsync(host);

        Assert.IsTrue(asked, "the reservation was approved while Bold was being asked");
        await AssertReservedAndNothingStoredAsync(host, response);
        Assert.AreEqual(1, host.Cloud.TransactionsRolledBack, "the transaction is given up, so it holds no locks");
    }

    [TestMethod]
    public async Task AReservationApprovedWhileBoldIsBeingAskedStopsTheRequestWhenTheSlotsAreReadFromFirestore()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();
        host.Bold.AddUser("mila@scpp.nl", 5201);
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Start, TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam")).DateTime);
        host.Bold.BeforeUserSearchAsync = () => {
            // The booking API holds the whole day, with the hours of its dayparts.
            foreach (var (daypart, from, to) in new[] { ("ochtend", 8, 12), ("middag", 12, 17), ("avond", 17, 22) }) {
                host.Cloud.Slots.Add(day, daypart, from, to);
            }

            return Task.CompletedTask;
        };

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(new TokenSpec { Email = "mila@scpp.nl" }),
            AccessTestHost.SubmitJson(FakeBookedSlots.At(day.Year, day.Month, day.Day, 13), Duration));

        await AssertReservedAndNothingStoredAsync(host, response);
    }

    [TestMethod]
    public async Task TheRequestIsCreatedAsTheCommitOfTheTransactionThatReadTheSlotsAgain()
    {
        await using var host = await AccessTestHost.StartWithFirestoreSlotsAsync();

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var calls = host.Cloud.FirestoreCalls.ToArray();
        // The first check reads without a transaction; then the transaction reads the slots again and commits the request.
        Assert.HasCount(3, calls);
        Assert.IsNull(JsonNode.Parse(calls[0].Body)!["transaction"], "the first check is an ordinary read");
        var transaction = JsonNode.Parse(calls[1].Body)!["transaction"]!.GetValue<string>();
        Assert.EndsWith(":runQuery", calls[1].Path);
        Assert.AreEqual("access-requests", calls[2].Path.Split('/')[^1]);
        Assert.AreEqual(1, host.Cloud.TransactionsBegun);
        Assert.StartsWith("dHJhbnNhY3Rpb24", transaction);
        Assert.AreEqual(0, host.Cloud.TransactionsRolledBack, "a commit ends the transaction");
        Assert.AreEqual(1, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task AFreePeriodIsStoredAndTheBoardIsMailed()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(1, host.Cloud.Writes);
        Assert.HasCount(1, host.Gmail.Mail);
    }

    [TestMethod]
    public async Task ACommitThatFirestoreAbortsIsTriedAgainInANewTransaction()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.Conflict);

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(2, host.Cloud.TransactionsBegun);
        Assert.HasCount(3, host.Slots.Reads, "the first check, and the slots again for each of the two transactions");
        Assert.AreEqual(1, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task AReservationThatAppearsBetweenTwoTriesStopsTheRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.Conflict);
        // The commit is aborted because something changed; the next try finds the period held.
        host.Slots.AfterReads(2, () => host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4)));

        using var response = await SubmitAsync(host);

        await AssertReservedAndNothingStoredAsync(host, response);
    }

    [TestMethod]
    public async Task ATransactionThatCannotBeBegunStoresNothingAndTheAnswerIs503()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.BeginTransactionStatus = HttpStatusCode.ServiceUnavailable;

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("unavailable", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.Contains("FailureCategory=\"provider-error\"", host.LogText());
    }

    [TestMethod]
    public async Task SlotsThatCannotBeReadInTheTransactionStoreNothingAndTheTransactionIsGivenUp()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Bold.AddUser("mila@scpp.nl", 5201);
        host.Bold.BeforeUserSearchAsync = () => {
            host.Slots.Down = true;
            return Task.CompletedTask;
        };

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.AreEqual(1, host.Cloud.TransactionsRolledBack);
    }

    [TestMethod]
    public async Task ATransactionThatCannotBeGivenUpDoesNotChangeTheAnswer()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Slots.Hold(Start.AddHours(-1), Start.AddHours(4));
        host.Bold.BeforeUserSearchAsync = () => Task.CompletedTask;
        // Only the transaction sees the reservation: the first check is told the period is free.
        host.Slots.HideFromTheFirstRead = true;
        host.Cloud.RollbackStatus = HttpStatusCode.InternalServerError;

        using var response = await SubmitAsync(host);

        await AssertReservedAndNothingStoredAsync(host, response);
        Assert.AreEqual(1, host.Cloud.TransactionsRolledBack);
        Assert.Contains("could not be rolled back", host.LogText());
    }

    [TestMethod]
    public async Task ARunOfAbortedTransactionsGivesUp()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.FirestoreAnswers(HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict);

        using var response = await SubmitAsync(host);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(3, host.Cloud.TransactionsBegun);
        Assert.AreEqual(0, host.Cloud.Writes);
        Assert.IsEmpty(host.Gmail.Mail);
        Assert.Contains("FailureCategory=\"contention\"", host.LogText());
    }
}
