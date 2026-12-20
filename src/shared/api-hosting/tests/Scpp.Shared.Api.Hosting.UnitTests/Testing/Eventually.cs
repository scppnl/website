namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

public static class Eventually
{
    public static async Task<bool> TrueAsync(Func<bool> condition, int seconds = 10)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline) {
            if (condition()) {
                return true;
            }

            await Task.Delay(25);
        }

        return condition();
    }
}
