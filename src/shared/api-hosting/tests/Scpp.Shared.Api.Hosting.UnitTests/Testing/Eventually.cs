namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

public static class Eventually
{
    /// <summary>Waits for something that happens in the background, such as a span that ends after the response was sent.</summary>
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
