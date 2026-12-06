using Scpp.Foundation.Access.Api.Email;

namespace Scpp.Foundation.Access.Api.UnitTests.Email;

[TestClass]
public sealed class DutchDateTimeTests
{
    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute) => new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    [TestMethod]
    public void AWinterDayIsAnHourAheadOfUtc() =>
        Assert.AreEqual("maandag 28 december 2026 van 17:00 tot 23:00", DutchDateTime.Period(Utc(2026, 12, 28, 16, 0), Utc(2026, 12, 28, 22, 0)));

    [TestMethod]
    public void ASummerDayIsTwoHoursAheadOfUtc() =>
        Assert.AreEqual("zaterdag 17 juli 2027 van 10:00 tot 14:30", DutchDateTime.Period(Utc(2027, 7, 17, 8, 0), Utc(2027, 7, 17, 12, 30)));

    [TestMethod]
    public void ThePeriodFollowsTheClocksAcrossTheSwitchToSummerTime() =>
        // At 02:00 CET on 28 March 2027 the clocks go to 03:00 CEST.
        Assert.AreEqual("zondag 28 maart 2027 van 01:30 tot 05:30", DutchDateTime.Period(Utc(2027, 3, 28, 0, 30), Utc(2027, 3, 28, 3, 30)));

    [TestMethod]
    public void APeriodThatPassesLocalMidnightNamesBothDays() =>
        // 23:30 on Monday to 00:30 on Tuesday in Amsterdam, which is still one evening in UTC.
        Assert.AreEqual("maandag 28 december 2026 23:30 tot dinsdag 29 december 2026 00:30",
            DutchDateTime.Period(Utc(2026, 12, 28, 22, 30), Utc(2026, 12, 28, 23, 30)));

    [TestMethod]
    public void APeriodOfSeveralDaysNamesBothDays() =>
        Assert.AreEqual("vrijdag 1 januari 2027 08:00 tot zondag 3 januari 2027 18:00",
            DutchDateTime.Period(Utc(2027, 1, 1, 7, 0), Utc(2027, 1, 3, 17, 0)));

    [TestMethod]
    public void EveryDayOfTheWeekHasItsDutchName()
    {
        // 28 December 2026 is a Monday.
        var week = Enumerable.Range(0, 7).Select(offset => Utc(2026, 12, 28, 12, 0).AddDays(offset))
            .Select(day => DutchDateTime.Period(day, day.AddHours(1)).Split(' ')[0]).ToArray();
        CollectionAssert.AreEqual(new[] { "maandag", "dinsdag", "woensdag", "donderdag", "vrijdag", "zaterdag", "zondag" }, week);
    }

    [TestMethod]
    public void EveryMonthHasItsDutchName()
    {
        var months = Enumerable.Range(1, 12).Select(month => Utc(2027, month, 15, 12, 0))
            .Select(day => DutchDateTime.Period(day, day.AddHours(1)).Split(' ')[2]).ToArray();
        CollectionAssert.AreEqual(
            new[] { "januari", "februari", "maart", "april", "mei", "juni", "juli", "augustus", "september", "oktober", "november", "december" }, months);
    }

    [TestMethod]
    public void TheCultureOfTheMachineMakesNoDifference()
    {
        var original = Thread.CurrentThread.CurrentCulture;
        try {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
            Assert.AreEqual("maandag 28 december 2026 van 17:00 tot 23:00", DutchDateTime.Period(Utc(2026, 12, 28, 16, 0), Utc(2026, 12, 28, 22, 0)));
        } finally {
            Thread.CurrentThread.CurrentCulture = original;
        }
    }
}
